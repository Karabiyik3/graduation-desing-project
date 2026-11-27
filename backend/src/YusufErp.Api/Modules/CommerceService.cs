using Microsoft.EntityFrameworkCore;
using YusufErp.Api.Domain;
using YusufErp.Api.Persistence;
using YusufErp.Contracts.Erp;

namespace YusufErp.Api.Modules;

public sealed class CommerceService(ErpDbContext db, InventoryService inventory, FinanceService finance, TimeProvider time)
{
    public async Task<OrderDto> SaveAsync(OrderInput input, CancellationToken ct)
    {
        Rules.Items(input.Lines); Rules.Distinct(input.Lines.Select(x => x.ProductId));
        Rules.Require(input.Kind is "Sales" or "Purchase", "invalid_order_kind", "Choose Sales or Purchase.");
        var partner = Rules.Found(await db.Set<Partner>().FindAsync([input.PartnerId], ct));
        Rules.Require(partner.Active && partner.Kind == (input.Kind == "Sales" ? "Customer" : "Supplier"), "invalid_order_partner", "Use an active partner of the matching kind.");
        var order = input.Id is null ? new OrderRecord { Kind = input.Kind, Status = input.Kind == "Sales" ? "Confirmed" : "Draft" } : Rules.Found(await db.Set<OrderRecord>().FindAsync([input.Id.Value], ct));
        if (input.Id is not null)
        {
            Rules.Version(order.Version, input.ExpectedVersion);
            Rules.Require(order.Kind == input.Kind && order.Status is "Draft" or "Confirmed", "order_not_editable", "The order is no longer editable.", 409);
            Rules.Require(!await db.Set<Delivery>().AnyAsync(x => x.OrderId == order.Id, ct) && !await db.Set<Receipt>().AnyAsync(x => x.OrderId == order.Id, ct),
                "order_fulfilled", "An order with fulfilment history cannot be edited.", 409);
            db.RemoveRange(await db.Set<OrderLine>().Where(x => x.OrderId == order.Id).ToArrayAsync(ct));
        }
        order.Number = Rules.Text(input.Number, 80); order.PartnerId = partner.Id; order.Net = 0; order.Tax = 0;
        foreach (var item in input.Lines)
        {
            var product = Rules.Found(await db.Set<Product>().FindAsync([item.ProductId], ct));
            Rules.Require(product.Active, "inactive_product", "The product is inactive.");
            var value = Rules.LineTotal(item.Quantity, item.UnitPrice, item.DemoTaxRate);
            order.Net += value.Net; order.Tax += value.Tax;
            db.Add(new OrderLine { OrderId = order.Id, ProductId = product.Id, Quantity = item.Quantity, UnitPrice = item.UnitPrice, DemoTaxRate = item.DemoTaxRate });
        }
        if (input.Id is null) db.Add(order);
        await db.SaveChangesAsync(ct);
        return Dto(order);
    }

    public async Task<OrderDto> SubmitAsync(Guid id, VersionInput input, CancellationToken ct)
    {
        await db.LockAsync<OrderRecord>([id], ct);
        var order = Rules.Found(await db.Set<OrderRecord>().FindAsync([id], ct)); Rules.Version(order.Version, input.ExpectedVersion);
        Rules.Require(order.Kind == "Purchase" && order.Status == "Draft", "invalid_order_state", "Only a purchase draft can be submitted.", 409);
        Rules.Require(await db.Set<OrderLine>().AnyAsync(x => x.OrderId == id, ct), "empty_order", "Add order lines first.");
        order.Status = "PendingApproval"; await db.SaveChangesAsync(ct); return Dto(order);
    }

    public async Task<OrderDto> DecideAsync(Guid id, DecisionInput input, Guid actorId, CancellationToken ct)
    {
        await db.LockAsync<OrderRecord>([id], ct);
        var order = Rules.Found(await db.Set<OrderRecord>().FindAsync([id], ct)); Rules.Version(order.Version, input.ExpectedVersion);
        Rules.Require(order.Kind == "Purchase" && order.Status == "PendingApproval", "invalid_order_state", "Only a pending purchase can be decided.", 409);
        db.Add(new PurchaseDecision { OrderId = id, ActorId = actorId, Decision = input.Approve ? "Approved" : "Rejected", Reason = Rules.Text(input.Reason, 500), OrderVersion = order.Version, DecidedAt = time.GetUtcNow() });
        order.Status = input.Approve ? "Approved" : "Rejected";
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
            var previous = receive
                ? await db.Set<ReceiptLine>().Where(x => x.OrderLineId == source.Id).SumAsync(x => x.Quantity, ct)
                : await db.Set<DeliveryLine>().Where(x => x.OrderLineId == source.Id).SumAsync(x => x.Quantity, ct);
            Rules.Require(item.Quantity <= source.Quantity - previous, "excess_fulfilment", "Quantity exceeds the remaining order quantity.", 409);
            changes.Add(new(source.ProductId, input.WarehouseId, receive ? item.Quantity : -item.Quantity, receive ? Rules.Money(item.Quantity * source.UnitPrice) : null));
            if (receive) db.Add(new ReceiptLine { ReceiptId = fulfilmentId, OrderLineId = source.Id, Quantity = item.Quantity, UnitCost = source.UnitPrice });
            else db.Add(new DeliveryLine { DeliveryId = fulfilmentId, OrderLineId = source.Id, Quantity = item.Quantity });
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
            var fulfilled = receive
                ? await db.Set<ReceiptLine>().Where(x => x.OrderLineId == line.Id).SumAsync(x => x.Quantity, ct)
                : await db.Set<DeliveryLine>().Where(x => x.OrderLineId == line.Id).SumAsync(x => x.Quantity, ct);
            if (fulfilled < line.Quantity) outstanding = true;
        }
        if (!outstanding) { order.Status = "Fulfilled"; await db.SaveChangesAsync(ct); }
        return new(fulfilmentId, posting.Movement.Id, journal.Id, order.Version);
    }

    public static OrderDto Dto(OrderRecord order) => new(order.Id, order.Number, order.Kind, order.PartnerId, order.Status, order.Net, order.Tax, order.Version, order.CreatedAt);
}
