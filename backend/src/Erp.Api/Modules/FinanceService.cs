using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Modules;

public sealed class FinanceService(ErpDbContext db, TimeProvider time)
{
    public async Task<Guid> AccountAsync(string code, CancellationToken ct) => Rules.Found(await db.Set<Account>().SingleOrDefaultAsync(x => x.Code == code && x.Active, ct)).Id;

    public async Task<Journal> PostAsync(string sourceType, Guid sourceId, Guid requestId, IEnumerable<JournalItem> items, string reason, CancellationToken ct,
        string? reference = null, Guid? reversalOf = null)
    {
        var lines = items.Where(x => x.Debit != 0 || x.Credit != 0).ToArray();
        Rules.Require(lines.Length <= 100, "invalid_journal_lines", "At most 100 nonzero journal lines are allowed.");
        foreach (var line in lines)
        {
            Rules.Precision(line.Debit, 2); Rules.Precision(line.Credit, 2);
            Rules.Require(line.Debit >= 0 && line.Credit >= 0 && (line.Debit > 0 ^ line.Credit > 0), "invalid_journal_line", "Use exactly one positive debit or credit per line.");
        }
        Rules.Require((lines.Length == 0 || lines.Length >= 2) && lines.Sum(x => x.Debit) == lines.Sum(x => x.Credit), "unbalanced_journal", "Total debits must equal total credits.");
        var accounts = lines.Select(x => x.AccountId).Distinct().ToArray();
        Rules.Require(await db.Set<Account>().CountAsync(x => accounts.Contains(x.Id) && x.Active, ct) == accounts.Length, "invalid_account", "All accounts must exist and be active.");
        var journal = new Journal { SourceType = sourceType, SourceId = sourceId, RequestId = requestId, PostedAt = time.GetUtcNow(), Reason = Rules.Text(reason, 500), ReversalOf = reversalOf };
        journal.Reference = reference is null ? $"J-{journal.Id:N}" : Rules.Text(reference, 100);
        db.Add(journal);
        db.AddRange(lines.Select(line => new JournalLine { JournalId = journal.Id, AccountId = line.AccountId, Debit = line.Debit, Credit = line.Credit }));
        return journal;
    }

    public async Task<EntityResult> ManualAsync(JournalInput input, Guid requestId, CancellationToken ct)
    {
        Rules.Items(input.Lines);
        Rules.Require(input.Lines.Length >= 2 && input.Lines.All(x => x.Debit > 0 || x.Credit > 0), "invalid_journal_lines", "A manual journal requires at least two positive posting lines.");
        var journal = await PostAsync("Manual", Guid.NewGuid(), requestId, input.Lines, input.Reason, ct, input.Reference);
        journal.SourceId = journal.Id;
        await db.SaveChangesAsync(ct);
        return new(journal.Id);
    }

    public async Task<Journal> ReverseInternalAsync(Journal original, string reason, Guid requestId, CancellationToken ct)
    {
        Rules.Require(original.ReversalOf is null && !await db.Set<Journal>().AnyAsync(x => x.ReversalOf == original.Id, ct), "already_reversed", "This journal cannot be reversed again.", 409);
        var lines = await db.Set<JournalLine>().Where(x => x.JournalId == original.Id).ToArrayAsync(ct);
        return await PostAsync("Reversal", original.SourceId, requestId, lines.Select(x => new JournalItem(x.AccountId, x.Credit, x.Debit)), reason, ct, reversalOf: original.Id);
    }

    public async Task<EntityResult> ReverseAsync(Guid id, ReversalInput input, Guid requestId, CancellationToken ct)
    {
        await db.LockAsync<Journal>([id], ct);
        var original = Rules.Found(await db.Set<Journal>().FindAsync([id], ct));
        Rules.Require(original.SourceType == "Manual", "source_correction_required", "A source-generated journal must be corrected together with its owning business operation.", 409);
        var reversal = await ReverseInternalAsync(original, input.Reason, requestId, ct);
        await db.SaveChangesAsync(ct);
        return new(reversal.Id);
    }

    public async Task<InvoiceResult> InvoiceAsync(InvoiceInput input, Guid requestId, CancellationToken ct)
    {
        Rules.Items(input.Lines); Rules.Distinct(input.Lines.Select(x => x.ProductId));
        Rules.Require(input.Kind is "Sale" or "Purchase", "invalid_invoice_kind", "Choose Sale or Purchase.");
        Rules.Require(input.OrderId is not null, "source_required", "An eligible order source is required.");
        await db.LockAsync<OrderRecord>([input.OrderId!.Value], ct);
        var order = Rules.Found(await db.Set<OrderRecord>().FindAsync([input.OrderId.Value], ct));
        Rules.Version(order.Version, input.ExpectedSourceVersion);
        var expectedKind = input.Kind == "Sale" ? "Sales" : "Purchase";
        Rules.Require(order.Kind == expectedKind && order.PartnerId == input.PartnerId && order.Status is "Confirmed" or "Approved" or "Fulfilled", "invalid_invoice_source", "The order is not an eligible source.", 409);
        var partner = Rules.Found(await db.Set<Partner>().FindAsync([input.PartnerId], ct));
        Rules.Require(partner.Active, "inactive_partner", "The partner is inactive.", 409);
        if (input.Kind == "Purchase")
        {
            Rules.Require(input.ReceiptId is not null, "receipt_required", "A supplier invoice must reference goods received.");
            var receipt = Rules.Found(await db.Set<Receipt>().FindAsync([input.ReceiptId!.Value], ct));
            Rules.Require(receipt.OrderId == order.Id, "invalid_receipt", "The receipt belongs to another order.");
        }
        else Rules.Require(input.ReceiptId is null, "invalid_receipt", "A sales invoice cannot reference a supplier receipt.");
        var orderLines = await db.Set<OrderLine>().Where(x => x.OrderId == order.Id).ToArrayAsync(ct);
        var invoice = new Invoice { Number = Rules.Text(input.Number, 80), Kind = input.Kind, PartnerId = partner.Id, OrderId = order.Id, ReceiptId = input.ReceiptId, Status = "Posted",
            DueDate = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(partner.PaymentTermDays) };
        decimal net = 0, tax = 0;
        foreach (var item in input.Lines)
        {
            var source = Rules.Found(orderLines.SingleOrDefault(x => x.ProductId == item.ProductId));
            Rules.Require(source.UnitPrice == item.UnitPrice && source.DemoTaxRate == item.DemoTaxRate, "source_price_changed", "Use the captured source price and demo tax rate.", 409);
            var fulfilled = input.Kind == "Sale"
                ? await db.Set<DeliveryLine>().Where(x => x.OrderLineId == source.Id).SumAsync(x => x.Quantity, ct)
                    - await db.Set<OrderReturnLine>().Where(x => x.OrderLineId == source.Id).SumAsync(x => x.Quantity, ct)
                : await db.Set<ReceiptLine>().Where(x => x.OrderLineId == source.Id && x.ReceiptId == input.ReceiptId).SumAsync(x => x.Quantity, ct)
                    - await db.Set<OrderReturnLine>().Where(x => x.OrderLineId == source.Id && x.ReceiptId == input.ReceiptId).SumAsync(x => x.Quantity, ct);
            var previouslyInvoiced = await (from il in db.Set<InvoiceLine>() join inv in db.Set<Invoice>() on il.InvoiceId equals inv.Id
                where inv.OrderId == order.Id && inv.Kind == input.Kind && (input.Kind == "Sale" || inv.ReceiptId == input.ReceiptId) && il.ProductId == item.ProductId select il.Quantity).SumAsync(ct);
            Rules.Require(item.Quantity <= fulfilled - previouslyInvoiced, "excess_invoice_quantity", "The invoice exceeds the uninvoiced fulfilled quantity.", 409);
            var calculated = Rules.LineTotal(item.Quantity, item.UnitPrice, item.DemoTaxRate);
            net += calculated.Net; tax += calculated.Tax;
            db.Add(new InvoiceLine { InvoiceId = invoice.Id, ProductId = item.ProductId, Quantity = item.Quantity, UnitPrice = item.UnitPrice, DemoTaxRate = item.DemoTaxRate, Net = calculated.Net, Tax = calculated.Tax });
        }
        invoice.Total = net + tax; Rules.Positive(invoice.Total);
        var lines = input.Kind == "Sale"
            ? new[] { new JournalItem(await AccountAsync("AR", ct), invoice.Total, 0), new JournalItem(await AccountAsync("REVENUE", ct), 0, net), new JournalItem(await AccountAsync("OUTPUT_TAX", ct), 0, tax) }
            : new[] { new JournalItem(await AccountAsync("RECEIPT_ACCRUAL", ct), net, 0), new JournalItem(await AccountAsync("INPUT_TAX", ct), tax, 0), new JournalItem(await AccountAsync("AP", ct), 0, invoice.Total) };
        invoice.JournalId = (await PostAsync("Invoice", invoice.Id, requestId, lines, "Synthetic invoice posting", ct)).Id;
        db.Add(invoice); await db.SaveChangesAsync(ct);
        return new(invoice.Id, invoice.JournalId, net, tax, invoice.Total, invoice.Total);
    }

    public async Task<PaymentResult> PaymentAsync(PaymentInput input, Guid requestId, CancellationToken ct)
    {
        Rules.Positive(input.Amount); Rules.Precision(input.Amount, 2);
        Rules.Require(input.Allocations is { Length: <= 100 }, "invalid_allocations", "At most 100 invoice allocations are allowed.");
        Rules.Distinct(input.Allocations.Select(x => x.InvoiceId));
        var partner = Rules.Found(await db.Set<Partner>().FindAsync([input.PartnerId], ct));
        Rules.Require(partner.Active, "inactive_partner", "The partner is inactive.", 409);
        var cash = Rules.Found(await db.Set<Account>().FindAsync([input.CashAccountId], ct));
        Rules.Require(cash.Active && cash.Kind == "Cash", "invalid_cash_account", "Use an active configured cash/bank account.");
        await db.LockAsync<Invoice>(input.Allocations.Select(x => x.InvoiceId), ct);
        var payment = new Payment { PartnerId = partner.Id, CashAccountId = cash.Id, Amount = input.Amount, RequestId = requestId };
        foreach (var allocation in input.Allocations)
        {
            Rules.Positive(allocation.Amount); Rules.Precision(allocation.Amount, 2);
            var invoice = Rules.Found(await db.Set<Invoice>().FindAsync([allocation.InvoiceId], ct));
            Rules.Require(invoice.PartnerId == partner.Id && invoice.Status == "Posted" && invoice.Kind == (partner.Kind == "Customer" ? "Sale" : "Purchase"), "invalid_payment_invoice", "The invoice is not eligible for this partner.");
            var used = await db.Set<Allocation>().Where(x => x.InvoiceId == invoice.Id).SumAsync(x => x.Amount, ct);
            Rules.Require(allocation.Amount <= invoice.Total - used, "excess_allocation", "Allocation exceeds the invoice balance.", 409);
            db.Add(new Allocation { PaymentId = payment.Id, InvoiceId = invoice.Id, Amount = allocation.Amount });
        }
        var total = input.Allocations.Sum(x => x.Amount);
        Rules.Require(total <= input.Amount, "excess_allocation", "Allocations exceed the payment amount.");
        var settlement = await AccountAsync(partner.Kind == "Customer" ? "AR" : "AP", ct);
        var lines = partner.Kind == "Customer"
            ? new[] { new JournalItem(cash.Id, input.Amount, 0), new JournalItem(settlement, 0, input.Amount) }
            : new[] { new JournalItem(settlement, input.Amount, 0), new JournalItem(cash.Id, 0, input.Amount) };
        payment.JournalId = (await PostAsync("Payment", payment.Id, requestId, lines, "Synthetic payment; no bank transfer", ct)).Id;
        db.Add(payment); await db.SaveChangesAsync(ct);
        return new(payment.Id, payment.JournalId, input.Amount, total, input.Amount - total);
    }
}
