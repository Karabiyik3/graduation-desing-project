using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Modules;

public sealed class FinanceService(ErpDbContext db, TimeProvider time)
{
    /// <summary>Invoice total minus payments and credit notes.</summary>
    public async Task<decimal> OutstandingAsync(Invoice invoice, CancellationToken ct) =>
        invoice.Total - await db.Set<Allocation>().Where(x => x.InvoiceId == invoice.Id).SumAsync(x => x.Amount, ct)
        - await db.Set<CreditNote>().Where(x => x.InvoiceId == invoice.Id).SumAsync(x => x.Total, ct);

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
        db.AddRange(lines.Select(line => new JournalLine { JournalId = journal.Id, AccountId = line.AccountId, Debit = line.Debit, Credit = line.Credit, CostCenter = Rules.OptionalText(line.CostCenter, 40) }));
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

    /// <summary>Sets (or replaces) the budget of one account for one month.</summary>
    public async Task<BudgetDto> BudgetAsync(BudgetInput input, CancellationToken ct)
    {
        Rules.Require(System.Text.RegularExpressions.Regex.IsMatch(input.Period ?? "", "^[0-9]{4}-(0[1-9]|1[0-2])$"), "invalid_period", "Use a month as yyyy-MM.");
        Rules.Nonnegative(input.Amount); Rules.Precision(input.Amount, 2);
        Rules.Require(await db.Set<Account>().AnyAsync(x => x.Id == input.AccountId && x.Active, ct), "invalid_account", "Choose an active account.");
        var budget = await db.Set<Budget>().SingleOrDefaultAsync(x => x.AccountId == input.AccountId && x.Period == input.Period, ct);
        if (budget is null) db.Add(budget = new Budget { AccountId = input.AccountId, Period = input.Period! });
        budget.Amount = input.Amount;
        await db.SaveChangesAsync(ct);
        return new(budget.Id, budget.AccountId, budget.Period, budget.Amount, budget.Version);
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
            Rules.Require(allocation.Amount <= await OutstandingAsync(invoice, ct), "excess_allocation", "Allocation exceeds the invoice balance.", 409);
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

    public async Task<CreditNoteResult> CreditNoteAsync(Guid invoiceId, CreditNoteInput input, Guid requestId, InventoryService inventory, CancellationToken ct)
    {
        Rules.Items(input.Lines); Rules.Distinct(input.Lines.Select(x => x.ProductId));
        var reason = Rules.Text(input.Reason, 160);
        await db.LockAsync<Invoice>([invoiceId], ct);
        var invoice = Rules.Found(await db.Set<Invoice>().FindAsync([invoiceId], ct));
        Rules.Require(invoice.Kind == "Sale" && invoice.Status == "Posted", "invalid_credit_source", "Credit notes are issued against posted sales invoices.", 409);
        var invoiceLines = await db.Set<InvoiceLine>().Where(x => x.InvoiceId == invoiceId).ToArrayAsync(ct);
        var note = new CreditNote { Number = Rules.Text(input.Number, 80), InvoiceId = invoiceId, PartnerId = invoice.PartnerId, Reason = reason, RequestId = requestId, WarehouseId = input.ReturnWarehouseId };
        var changes = new List<StockChange>();
        foreach (var item in input.Lines)
        {
            Rules.Positive(item.Quantity); Rules.Precision(item.Quantity);
            var source = Rules.Found(invoiceLines.SingleOrDefault(x => x.ProductId == item.ProductId));
            var credited = await (from l in db.Set<CreditNoteLine>() join n in db.Set<CreditNote>() on l.CreditNoteId equals n.Id
                where n.InvoiceId == invoiceId && l.ProductId == item.ProductId select l.Quantity).SumAsync(ct);
            Rules.Require(item.Quantity <= source.Quantity - credited, "excess_credit_quantity", "The credit exceeds the invoiced quantity not yet credited.", 409);
            var value = Rules.LineTotal(item.Quantity, source.UnitPrice, source.DemoTaxRate);
            decimal unitCost = 0;
            if (input.ReturnWarehouseId is { } warehouse)
            {
                // Goods come back at the cost they left with: the order's delivery stock lines for this product.
                var issued = await (from line in db.Set<StockLine>() join delivery in db.Set<Delivery>() on line.MovementId equals delivery.MovementId
                    where delivery.OrderId == invoice.OrderId && line.ProductId == item.ProductId select new { line.SignedQuantity, line.SignedValue }).ToArrayAsync(ct);
                var quantity = -issued.Sum(x => x.SignedQuantity);
                unitCost = quantity > 0 ? decimal.Round(-issued.Sum(x => x.SignedValue) / quantity, 4) : 0;
                changes.Add(new(item.ProductId, warehouse, item.Quantity, Rules.Money(item.Quantity * unitCost)));
            }
            note.Net += value.Net; note.Tax += value.Tax;
            db.Add(new CreditNoteLine { CreditNoteId = note.Id, ProductId = item.ProductId, Quantity = item.Quantity, UnitPrice = source.UnitPrice, DemoTaxRate = source.DemoTaxRate,
                Net = value.Net, Tax = value.Tax, UnitCost = unitCost });
        }
        note.Total = note.Net + note.Tax; Rules.Positive(note.Total);
        var outstanding = await OutstandingAsync(invoice, ct);
        Rules.Require(note.Total <= outstanding, "excess_credit", "The credit note exceeds the unpaid invoice balance; refunds of paid amounts are not supported.", 409);
        // One request posts one journal: the revenue reversal and, for returned goods, the stock value back from cost of sales.
        var items = new List<JournalItem> { new(await AccountAsync("REVENUE", ct), note.Net, 0), new(await AccountAsync("OUTPUT_TAX", ct), note.Tax, 0), new(await AccountAsync("AR", ct), 0, note.Total) };
        if (changes.Count > 0)
        {
            var posting = await inventory.PostAsync("Return", "CreditNote", note.Id, requestId, changes.ToArray(), reason, ct);
            note.MovementId = posting.Movement.Id;
            var value = posting.Lines.Sum(x => x.SignedValue);
            if (value > 0) items.AddRange([new(await AccountAsync("INVENTORY", ct), value, 0), new(await AccountAsync("COGS", ct), 0, value)]);
        }
        note.JournalId = (await PostAsync("CreditNote", note.Id, requestId, items, reason, ct)).Id;
        db.Add(note); await db.SaveChangesAsync(ct);
        return new(note.Id, note.JournalId, note.MovementId, note.Net, note.Tax, note.Total, outstanding - note.Total);
    }
}
