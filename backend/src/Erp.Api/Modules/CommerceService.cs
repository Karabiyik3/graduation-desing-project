using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Modules;

public sealed class CommerceService(ErpDbContext db, InventoryService inventory, FinanceService finance, TimeProvider time, Notifier notifier)
{
    public async Task<OrderDto> SaveAsync(OrderInput input, CancellationToken ct)
    {
        Rules.Items(input.Lines); Rules.Distinct(input.Lines.Select(x => x.ProductId));
        Rules.Require(input.Kind is "Sales" or "Purchase", "invalid_order_kind", "Choose Sales or Purchase.");
        var currency = input.Currency ?? "TRY";
        Rules.Require(Currencies.Contains(currency), "invalid_currency", "Use TRY, USD, EUR or GBP.");
        var rate = currency == "TRY" ? 1 : input.ExchangeRate ?? 0;
        Rules.Require(rate > 0 && rate <= 100000 && (currency != "TRY" || input.ExchangeRate is null or 1), "invalid_exchange_rate", "Give a positive exchange rate for a foreign currency.");
        Rules.Precision(rate, 4);
        var partner = Rules.Found(await db.Set<Partner>().FindAsync([input.PartnerId], ct));
        Rules.Require(partner.Active && partner.Kind == (input.Kind == "Sales" ? "Customer" : "Supplier"), "invalid_order_partner", "Use an active partner of the matching kind.");
        Rules.Require(!input.Quote || input.Kind == "Sales", "invalid_quote", "Only sales orders can start as a quote.");
        var order = input.Id is null ? new OrderRecord { Kind = input.Kind, Status = input.Kind == "Sales" ? (input.Quote ? "Quote" : "Confirmed") : "Draft" } : Rules.Found(await db.Set<OrderRecord>().FindAsync([input.Id.Value], ct));
        if (input.Id is not null)
        {
            Rules.Version(order.Version, input.ExpectedVersion);
            Rules.Require(order.Kind == input.Kind && order.Status is "Quote" or "Draft" or "Confirmed", "order_not_editable", "The order is no longer editable.", 409);
            Rules.Require(!await db.Set<Delivery>().AnyAsync(x => x.OrderId == order.Id, ct) && !await db.Set<Receipt>().AnyAsync(x => x.OrderId == order.Id, ct),
                "order_fulfilled", "An order with fulfilment history cannot be edited.", 409);
            db.RemoveRange(await db.Set<OrderLine>().Where(x => x.OrderId == order.Id).ToArrayAsync(ct));
        }
        order.Number = Rules.Text(input.Number, 80); order.PartnerId = partner.Id; order.Net = 0; order.Tax = 0;
        if (input.WarehouseId is not null)
            Rules.Require((await db.Set<Warehouse>().FindAsync([input.WarehouseId.Value], ct))?.Active == true, "inactive_warehouse", "Use an active warehouse.");
        order.WarehouseId = input.WarehouseId; order.Note = Rules.OptionalText(input.Note, 500);
        order.Currency = currency; order.ExchangeRate = rate;
        if (order.Status == "Quote")
        {
            Rules.Require(input.ValidUntil is null || input.ValidUntil >= Today(), "invalid_valid_until", "A quote must be valid until today or later.");
            order.ValidUntil = input.ValidUntil;
        }
        else Rules.Require(input.ValidUntil is null, "invalid_valid_until", "Only a sales quote has a validity date.");
        foreach (var item in input.Lines)
        {
            var product = Rules.Found(await db.Set<Product>().FindAsync([item.ProductId], ct));
            Rules.Require(product.Active, "inactive_product", "The product is inactive.");
            var value = Rules.LineTotal(item.Quantity, item.UnitPrice, item.DemoTaxRate);
            order.Net += value.Net; order.Tax += value.Tax;
            db.Add(new OrderLine { OrderId = order.Id, ProductId = product.Id, Quantity = item.Quantity, UnitPrice = item.UnitPrice, DemoTaxRate = item.DemoTaxRate });
        }
        if (order.Kind == "Sales" && order.Status == "Confirmed") await EnsureCreditAsync(partner, order.Net + order.Tax, order.Id, ct);
        if (input.Id is null) db.Add(order);
        await db.SaveChangesAsync(ct);
        return Dto(order);
    }

    public static readonly string[] Currencies = ["TRY", "USD", "EUR", "GBP"];

    private DateOnly Today() => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    /// <summary>Open receivables plus uninvoiced confirmed orders plus the new amount must stay within the customer's limit (0 = no limit).</summary>
    private async Task EnsureCreditAsync(Partner partner, decimal additional, Guid orderId, CancellationToken ct)
    {
        if (partner.CreditLimit <= 0) return;
        var invoiced = await db.Set<Invoice>().Where(x => x.PartnerId == partner.Id && x.Kind == "Sale" && x.Status == "Posted").SumAsync(x => x.Total, ct);
        var paid = await (from a in db.Set<Allocation>() join i in db.Set<Invoice>() on a.InvoiceId equals i.Id where i.PartnerId == partner.Id && i.Kind == "Sale" select a.Amount).SumAsync(ct)
            + await db.Set<CreditNote>().Where(x => x.PartnerId == partner.Id).SumAsync(x => x.Total, ct);
        var orders = await db.Set<OrderRecord>().Where(x => x.PartnerId == partner.Id && x.Kind == "Sales" && x.Id != orderId && (x.Status == "Confirmed" || x.Status == "Fulfilled"))
            .Select(x => new { Gross = x.Net + x.Tax, Invoiced = db.Set<Invoice>().Where(i => i.OrderId == x.Id).Sum(i => (decimal?)i.Total) ?? 0 }).ToArrayAsync(ct);
        var exposure = invoiced - paid + orders.Sum(x => Math.Max(0, x.Gross - x.Invoiced)) + additional;
        Rules.Require(exposure <= partner.CreditLimit, "credit_limit_exceeded",
            $"The customer's credit limit of {partner.CreditLimit:N2} TRY would be exceeded (exposure {exposure:N2} TRY).", 409);
    }

    public async Task<OrderDto> CancelAsync(Guid id, CancelInput input, CancellationToken ct)
    {
        var reason = Rules.Text(input.Reason, 160);
        await db.LockAsync<OrderRecord>([id], ct);
        var order = Rules.Found(await db.Set<OrderRecord>().FindAsync([id], ct)); Rules.Version(order.Version, input.ExpectedVersion);
        Rules.Require(order.Status is "Quote" or "Draft" or "Confirmed" or "PendingApproval" or "Approved", "invalid_order_state", "Only an open order can be cancelled.", 409);
        Rules.Require(!await db.Set<Delivery>().AnyAsync(x => x.OrderId == id, ct) && !await db.Set<Receipt>().AnyAsync(x => x.OrderId == id, ct),
            "order_fulfilled", "An order with deliveries or receipts cannot be cancelled; record a return instead.", 409);
        order.Status = "Cancelled"; order.CancelReason = reason;
        await db.SaveChangesAsync(ct); return Dto(order);
    }

    public async Task<OrderDto> SubmitAsync(Guid id, VersionInput input, CancellationToken ct)
    {
        await db.LockAsync<OrderRecord>([id], ct);
        var order = Rules.Found(await db.Set<OrderRecord>().FindAsync([id], ct)); Rules.Version(order.Version, input.ExpectedVersion);
        Rules.Require(order.Kind == "Purchase" && order.Status == "Draft", "invalid_order_state", "Only a purchase draft can be submitted.", 409);
        Rules.Require(await db.Set<OrderLine>().AnyAsync(x => x.OrderId == id, ct), "empty_order", "Add order lines first.");
        order.Status = "PendingApproval";
        notifier.ToCapability(Identity.Capabilities.Approve, "PurchaseSubmitted", $"Purchase {order.Number} is waiting for your decision",
            $"Purchase {order.Number} was submitted for approval.\nNet amount: {order.Net:N2} TRY, demo VAT {order.Tax:N2} TRY.", $"/purchasing/{order.Number}");
        await db.SaveChangesAsync(ct); return Dto(order);
    }

    public async Task<OrderDto> DecideAsync(Guid id, DecisionInput input, Guid actorId, CancellationToken ct)
    {
        await db.LockAsync<OrderRecord>([id], ct);
        var order = Rules.Found(await db.Set<OrderRecord>().FindAsync([id], ct)); Rules.Version(order.Version, input.ExpectedVersion);
        Rules.Require(order.Kind == "Purchase" && order.Status == "PendingApproval", "invalid_order_state", "Only a pending purchase can be decided.", 409);
        db.Add(new PurchaseDecision { OrderId = id, ActorId = actorId, Decision = input.Approve ? "Approved" : "Rejected", Reason = Rules.Text(input.Reason, 500), OrderVersion = order.Version, DecidedAt = time.GetUtcNow() });
        order.Status = input.Approve ? "Approved" : "Rejected";
        notifier.ToUser(order.CreatedBy, "PurchaseDecided", $"Purchase {order.Number} was {order.Status.ToLowerInvariant()}",
            $"Your purchase {order.Number} was {order.Status.ToLowerInvariant()}.\nReason: {input.Reason}", $"/purchasing/{order.Number}");
        await db.SaveChangesAsync(ct); return Dto(order);
    }

    public async Task<FulfilmentResult> FulfilAsync(Guid id, FulfilmentInput input, Guid requestId, bool receive, CancellationToken ct)
    {
        Rules.Items(input.Lines); Rules.Distinct(input.Lines.Select(x => x.OrderLineId));
        await db.LockAsync<OrderRecord>([id], ct);
        var order = Rules.Found(await db.Set<OrderRecord>().FindAsync([id], ct)); Rules.Version(order.Version, input.ExpectedVersion);
        Rules.Require(order.Kind == (receive ? "Purchase" : "Sales") && order.Status == (receive ? "Approved" : "Confirmed"), "invalid_order_state", "The order is not eligible for fulfilment.", 409);
        var sourceLines = await db.Set<OrderLine>().Where(x => x.OrderId == id).ToArrayAsync(ct);
        var fulfilmentId = Guid.NewGuid(); var changes = new List<StockChange>();
        foreach (var item in input.Lines)
        {
            Rules.Positive(item.Quantity);
            var source = Rules.Found(sourceLines.SingleOrDefault(x => x.Id == item.OrderLineId));
            var previous = await FulfilledAsync(source.Id, receive, ct);
            Rules.Require(item.Quantity <= source.Quantity - previous, "excess_fulfilment", "Quantity exceeds the remaining order quantity.", 409);
            changes.Add(new(source.ProductId, input.WarehouseId, receive ? item.Quantity : -item.Quantity, receive ? Rules.Money(item.Quantity * source.UnitPrice) : null));
            var lot = Rules.OptionalText(item.Lot, 60);
            if (receive) db.Add(new ReceiptLine { ReceiptId = fulfilmentId, OrderLineId = source.Id, Quantity = item.Quantity, UnitCost = source.UnitPrice, Lot = lot });
            else db.Add(new DeliveryLine { DeliveryId = fulfilmentId, OrderLineId = source.Id, Quantity = item.Quantity, Lot = lot });
        }
        var posting = await inventory.PostAsync(receive ? "Receipt" : "Delivery", receive ? "Receipt" : "Delivery", fulfilmentId, requestId, changes.ToArray(), "Order fulfilment", ct);
        var total = Math.Abs(posting.Lines.Sum(x => x.SignedValue));
        var invAccount = await finance.AccountAsync("INVENTORY", ct);
        var offset = await finance.AccountAsync(receive ? "RECEIPT_ACCRUAL" : "COGS", ct);
        var journal = await finance.PostAsync(receive ? "Receipt" : "Delivery", fulfilmentId, requestId,
            receive ? [new(invAccount, total, 0), new(offset, 0, total)] : [new(offset, total, 0), new(invAccount, 0, total)], "Order fulfilment", ct);
        if (receive) db.Add(new Receipt { Id = fulfilmentId, OrderId = id, WarehouseId = input.WarehouseId, MovementId = posting.Movement.Id, JournalId = journal.Id, RequestId = requestId });
        else db.Add(new Delivery { Id = fulfilmentId, OrderId = id, WarehouseId = input.WarehouseId, MovementId = posting.Movement.Id, JournalId = journal.Id, RequestId = requestId });
        // An explicit version increment also applies to partial fulfilment.
        order.Version++;
        await db.SaveChangesAsync(ct);
        var outstanding = false;
        foreach (var line in sourceLines)
        {
            var fulfilled = await FulfilledAsync(line.Id, receive, ct);
            if (fulfilled < line.Quantity) outstanding = true;
        }
        if (!outstanding) { order.Status = "Fulfilled"; await db.SaveChangesAsync(ct); }
        return new(fulfilmentId, posting.Movement.Id, journal.Id, order.Version);
    }

    /// <summary>Delivered or received quantity net of returns.</summary>
    private async Task<decimal> FulfilledAsync(Guid orderLineId, bool receive, CancellationToken ct) =>
        (receive ? await db.Set<ReceiptLine>().Where(x => x.OrderLineId == orderLineId).SumAsync(x => x.Quantity, ct)
                 : await db.Set<DeliveryLine>().Where(x => x.OrderLineId == orderLineId).SumAsync(x => x.Quantity, ct))
        - await db.Set<OrderReturnLine>().Where(x => x.OrderLineId == orderLineId).SumAsync(x => x.Quantity, ct);

    private async Task<decimal> ReturnableAsync(Guid orderId, Guid receiptId, OrderLine source, CancellationToken ct)
    {
        var received = await db.Set<ReceiptLine>().Where(x => x.ReceiptId == receiptId && x.OrderLineId == source.Id).SumAsync(x => x.Quantity, ct);
        var returned = await db.Set<OrderReturnLine>().Where(x => x.ReceiptId == receiptId && x.OrderLineId == source.Id).SumAsync(x => x.Quantity, ct);
        var invoiced = await (from il in db.Set<InvoiceLine>() join inv in db.Set<Invoice>() on il.InvoiceId equals inv.Id
            where inv.OrderId == orderId && inv.ReceiptId == receiptId && il.ProductId == source.ProductId select il.Quantity).SumAsync(ct);
        return received - returned - invoiced;
    }

    public async Task<OrderDto> ConfirmQuoteAsync(Guid id, VersionInput input, CancellationToken ct)
    {
        await db.LockAsync<OrderRecord>([id], ct);
        var order = Rules.Found(await db.Set<OrderRecord>().FindAsync([id], ct)); Rules.Version(order.Version, input.ExpectedVersion);
        Rules.Require(order.Kind == "Sales" && order.Status == "Quote", "invalid_order_state", "Only a sales quote can be confirmed.", 409);
        Rules.Require(order.ValidUntil is null || order.ValidUntil >= Today(), "quote_expired", "The quote has expired; create a new quote.", 409);
        await EnsureCreditAsync(Rules.Found(await db.Set<Partner>().FindAsync([order.PartnerId], ct)), order.Net + order.Tax, order.Id, ct);
        order.Status = "Confirmed"; await db.SaveChangesAsync(ct); return Dto(order);
    }

    /// <summary>Returns uninvoiced goods: stock and the delivery/receipt accounting are reversed in one transaction. Invoiced goods need a credit note (not supported yet).</summary>
    public async Task<ReturnResult> ReturnAsync(Guid id, ReturnInput input, Guid requestId, bool purchase, CancellationToken ct)
    {
        Rules.Items(input.Lines); Rules.Distinct(input.Lines.Select(x => x.OrderLineId));
        var reason = Rules.Text(input.Reason, 500);
        await db.LockAsync<OrderRecord>([id], ct);
        var order = Rules.Found(await db.Set<OrderRecord>().FindAsync([id], ct)); Rules.Version(order.Version, input.ExpectedVersion);
        Rules.Require(order.Kind == (purchase ? "Purchase" : "Sales") && order.Status is "Confirmed" or "Approved" or "Fulfilled", "invalid_order_state", "The order has nothing to return.", 409);
        Rules.Require(purchase || !input.ReceiptId.HasValue, "invalid_return_source", "A sales return cannot name a receipt.");
        var sourceLines = await db.Set<OrderLine>().Where(x => x.OrderId == id).ToArrayAsync(ct);
        if (purchase)
        {
            if (input.ReceiptId is { } named)
                Rules.Require(Rules.Found(await db.Set<Receipt>().FindAsync([named], ct)).OrderId == id, "invalid_return_source", "The receipt belongs to another order.");
            else
            {
                // No receipt named: use the latest receipt that can cover every returned line on its own.
                Guid? chosen = null;
                foreach (var receiptId in await db.Set<Receipt>().Where(x => x.OrderId == id).OrderByDescending(x => x.CreatedAt).Select(x => x.Id).ToArrayAsync(ct))
                {
                    var covers = true;
                    foreach (var item in input.Lines)
                    {
                        var line = sourceLines.SingleOrDefault(x => x.Id == item.OrderLineId);
                        if (line is null || await ReturnableAsync(id, receiptId, line, ct) < item.Quantity) { covers = false; break; }
                    }
                    if (covers) { chosen = receiptId; break; }
                }
                Rules.Require(chosen.HasValue, "excess_return", "No single receipt has enough received, not yet invoiced quantity. Return per receipt.", 409);
                input = input with { ReceiptId = chosen };
            }
        }
        var returnId = Guid.NewGuid(); var changes = new List<StockChange>();
        foreach (var item in input.Lines)
        {
            Rules.Positive(item.Quantity);
            var source = Rules.Found(sourceLines.SingleOrDefault(x => x.Id == item.OrderLineId));
            decimal available, unitCost;
            if (purchase)
            {
                available = await ReturnableAsync(id, input.ReceiptId!.Value, source, ct); unitCost = source.UnitPrice;
            }
            else
            {
                var invoiced = await (from il in db.Set<InvoiceLine>() join inv in db.Set<Invoice>() on il.InvoiceId equals inv.Id
                    where inv.OrderId == id && il.ProductId == source.ProductId select il.Quantity).SumAsync(ct);
                available = await FulfilledAsync(source.Id, false, ct) - invoiced;
                // Goods come back at the cost they left with: the order's delivery stock lines for this product.
                var issued = await (from line in db.Set<StockLine>() join delivery in db.Set<Delivery>() on line.MovementId equals delivery.MovementId
                    where delivery.OrderId == id && line.ProductId == source.ProductId select new { line.SignedQuantity, line.SignedValue }).ToArrayAsync(ct);
                var quantity = -issued.Sum(x => x.SignedQuantity);
                unitCost = quantity > 0 ? decimal.Round(-issued.Sum(x => x.SignedValue) / quantity, 4) : 0;
            }
            Rules.Require(item.Quantity <= available, "excess_return", "Only delivered or received, not yet invoiced quantity can be returned.", 409);
            var value = Rules.Money(item.Quantity * unitCost);
            changes.Add(new(source.ProductId, input.WarehouseId, purchase ? -item.Quantity : item.Quantity, purchase ? -value : value));
            db.Add(new OrderReturnLine { ReturnId = returnId, OrderLineId = source.Id, ReceiptId = input.ReceiptId, Quantity = item.Quantity, UnitCost = unitCost });
        }
        var posting = await inventory.PostAsync("Return", purchase ? "PurchaseReturn" : "SalesReturn", returnId, requestId, changes.ToArray(), reason, ct);
        var total = Math.Abs(posting.Lines.Sum(x => x.SignedValue));
        var invAccount = await finance.AccountAsync("INVENTORY", ct);
        var offset = await finance.AccountAsync(purchase ? "RECEIPT_ACCRUAL" : "COGS", ct);
        var journal = await finance.PostAsync(purchase ? "PurchaseReturn" : "SalesReturn", returnId, requestId,
            purchase ? [new(offset, total, 0), new(invAccount, 0, total)] : [new(invAccount, total, 0), new(offset, 0, total)], reason, ct);
        db.Add(new OrderReturn { Id = returnId, OrderId = id, Kind = order.Kind, ReceiptId = input.ReceiptId, WarehouseId = input.WarehouseId, MovementId = posting.Movement.Id, JournalId = journal.Id, RequestId = requestId, Reason = reason });
        if (order.Status == "Fulfilled") order.Status = purchase ? "Approved" : "Confirmed";
        order.Version++;
        await db.SaveChangesAsync(ct);
        return new(returnId, posting.Movement.Id, journal.Id, order.Version);
    }

    public static OrderDto Dto(OrderRecord order) => new(order.Id, order.Number, order.Kind, order.PartnerId, order.Status, order.Net, order.Tax, order.Version, order.CreatedAt, order.WarehouseId, order.Note, order.ValidUntil, order.CancelReason, order.Currency, order.ExchangeRate);
}
