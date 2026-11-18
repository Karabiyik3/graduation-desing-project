using Microsoft.EntityFrameworkCore;
using YusufErp.Api.Domain;
using YusufErp.Api.Persistence;
using YusufErp.Contracts.Erp;

namespace YusufErp.Api.Modules;

public sealed record StockChange(Guid ProductId, Guid WarehouseId, decimal SignedQuantity, decimal? ExactValue = null);
public sealed record StockPosting(StockMovement Movement, StockLine[] Lines);

public sealed class InventoryService(ErpDbContext db, FinanceService finance, TimeProvider time)
{
    public async Task<StockPosting> PostAsync(string kind, string sourceType, Guid sourceId, Guid requestId,
        StockChange[] changes, string reason, CancellationToken ct, Guid? reversalOf = null)
    {
        Rules.Items(changes); Rules.Distinct(changes.Select(x => (x.ProductId, x.WarehouseId)));
        var products = changes.Select(x => x.ProductId).Distinct().ToArray();
        var warehouses = changes.Select(x => x.WarehouseId).Distinct().ToArray();
        Rules.Require(await db.Set<Product>().CountAsync(x => products.Contains(x.Id) && x.Active, ct) == products.Length, "invalid_product", "Use active existing products.");
        Rules.Require(await db.Set<Warehouse>().CountAsync(x => warehouses.Contains(x.Id) && x.Active, ct) == warehouses.Length, "invalid_warehouse", "Use active existing warehouses.");
        var balances = new Dictionary<(Guid, Guid), StockBalance>();
        // Fixed lexical lock order includes absent balances; the row lock protects existing projections.
        foreach (var change in changes.OrderBy(x => x.ProductId.ToString("N"), StringComparer.Ordinal).ThenBy(x => x.WarehouseId.ToString("N"), StringComparer.Ordinal))
        {
            var key = $"stock:{change.ProductId:N}:{change.WarehouseId:N}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
            var balance = await db.Set<StockBalance>().FromSqlInterpolated($"SELECT * FROM erp.stock_balances WHERE product_id = {change.ProductId} AND warehouse_id = {change.WarehouseId} FOR UPDATE").SingleOrDefaultAsync(ct);
            if (balance is null)
            {
                balance = new() { ProductId = change.ProductId, WarehouseId = change.WarehouseId, Version = 1 };
                db.Add(balance);
            }
            balances.Add((change.ProductId, change.WarehouseId), balance);
        }
        var movement = new StockMovement { Kind = kind, SourceType = sourceType, SourceId = sourceId, RequestId = requestId,
            PostedAt = time.GetUtcNow(), ReversalOf = reversalOf, Reason = Rules.Text(reason, 500) };
        db.Add(movement);
        var lines = new List<StockLine>();
        foreach (var change in changes)
        {
            Rules.Precision(change.SignedQuantity); Rules.Require(change.SignedQuantity != 0, "zero_movement", "Stock quantity cannot be zero.");
            var balance = balances[(change.ProductId, change.WarehouseId)];
            var value = change.ExactValue ?? (change.SignedQuantity < 0
                ? -Rules.IssueValue(-change.SignedQuantity, balance.Quantity, balance.InventoryValue)
                : throw new DomainException(422, "incoming_value_required", "Incoming stock needs its authoritative value."));
            Rules.Precision(value, 2);
            Rules.Require(change.SignedQuantity > 0 && value >= 0 || change.SignedQuantity < 0 && value <= 0, "invalid_movement_value", "Stock quantity and value must have matching directions.");
            balance.Quantity += change.SignedQuantity; balance.InventoryValue += value;
            Rules.Require(balance.Quantity >= 0 && balance.InventoryValue >= 0 && (balance.Quantity != 0 || balance.InventoryValue == 0),
                "insufficient_stock_or_value", "The correction or issue exceeds the available stock/value.", 409);
            var line = new StockLine { MovementId = movement.Id, ProductId = change.ProductId, WarehouseId = change.WarehouseId,
                SignedQuantity = change.SignedQuantity, SignedValue = value };
            db.Add(line); lines.Add(line);
        }
        return new(movement, lines.ToArray());
    }

    public async Task<MovementResult> ManualAsync(MovementInput input, Guid requestId, CancellationToken ct)
    {
        Rules.Items(input.Lines); Rules.Distinct(input.Lines.Select(x => x.ProductId));
        Rules.Require(input.Kind is "In" or "Out" or "Transfer", "invalid_movement_kind", "Choose In, Out or Transfer.");
        Rules.Require(input.Kind == "Transfer" ? input.TargetWarehouseId.HasValue && input.TargetWarehouseId.Value != input.WarehouseId : input.TargetWarehouseId is null,
            "invalid_transfer", "A transfer needs two distinct warehouses; other movement kinds use one warehouse.");
        var id = Guid.NewGuid();
        var changes = new List<StockChange>();
        foreach (var item in input.Lines)
        {
            Rules.Positive(item.Quantity); Rules.Nonnegative(item.UnitCost);
            changes.Add(new(item.ProductId, input.WarehouseId, input.Kind == "In" ? item.Quantity : -item.Quantity,
                input.Kind == "In" ? Rules.Money(item.Quantity * item.UnitCost) : null));
        }
        if (input.Kind == "Transfer")
        {
            // Both sides are locked before valuation; preserve the source's full cent value.
            var pairs = changes.SelectMany(x => new[] { (x.ProductId, input.WarehouseId), (x.ProductId, input.TargetWarehouseId!.Value) })
                .OrderBy(x => x.ProductId.ToString("N"), StringComparer.Ordinal).ThenBy(x => x.Item2.ToString("N"), StringComparer.Ordinal);
            foreach (var pair in pairs)
            {
                var key = $"stock:{pair.ProductId:N}:{pair.Item2:N}";
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
            }
            foreach (var item in input.Lines)
            {
                var balance = Rules.Found(await db.Set<StockBalance>().SingleOrDefaultAsync(x => x.ProductId == item.ProductId && x.WarehouseId == input.WarehouseId, ct));
                var value = Rules.IssueValue(item.Quantity, balance.Quantity, balance.InventoryValue);
                var index = changes.FindIndex(x => x.ProductId == item.ProductId);
                changes[index] = changes[index] with { ExactValue = -value };
                changes.Add(new(item.ProductId, input.TargetWarehouseId!.Value, item.Quantity, value));
            }
        }
        var posting = await PostAsync(input.Kind, "ManualStock", id, requestId, changes.ToArray(), input.Reason, ct);
        posting.Movement.SourceId = posting.Movement.Id;
        var totalValue = posting.Lines.Where(x => x.WarehouseId == input.WarehouseId).Sum(x => Math.Abs(x.SignedValue));
        Guid? journalId = null;
        if (input.Kind != "Transfer")
        {
            var inventory = await finance.AccountAsync("INVENTORY", ct);
            var other = await finance.AccountAsync(input.Kind == "In" ? "OPENING_CLEARING" : "COGS", ct);
            var lines = input.Kind == "In"
                ? new[] { new JournalItem(inventory, totalValue, 0), new JournalItem(other, 0, totalValue) }
                : new[] { new JournalItem(other, totalValue, 0), new JournalItem(inventory, 0, totalValue) };
            journalId = (await finance.PostAsync("ManualStock", posting.Movement.Id, requestId, lines, input.Reason, ct)).Id;
        }
        await db.SaveChangesAsync(ct);
        return new(posting.Movement.Id, totalValue, journalId);
    }

    public async Task<MovementResult> ReverseAsync(Guid id, ReversalInput input, Guid requestId, CancellationToken ct)
    {
        await db.LockAsync<StockMovement>([id], ct);
        var original = Rules.Found(await db.Set<StockMovement>().FindAsync([id], ct));
        Rules.Require(original.SourceType == "ManualStock" && original.ReversalOf is null && !await db.Set<StockMovement>().AnyAsync(x => x.ReversalOf == id, ct),
            "source_correction_required", "Only an unreversed manual movement can be corrected through this route.", 409);
        var originalLines = await db.Set<StockLine>().Where(x => x.MovementId == id).ToArrayAsync(ct);
        var posting = await PostAsync("Reversal", "ManualStock", id, requestId, originalLines.Select(x => new StockChange(x.ProductId, x.WarehouseId, -x.SignedQuantity, -x.SignedValue)).ToArray(), input.Reason, ct, id);
        var journal = await db.Set<Journal>().SingleOrDefaultAsync(x => x.SourceType == "ManualStock" && x.SourceId == id, ct);
        Guid? journalId = journal is null ? null : (await finance.ReverseInternalAsync(journal, input.Reason, requestId, ct)).Id;
        await db.SaveChangesAsync(ct);
        return new(posting.Movement.Id, posting.Lines.Sum(x => Math.Abs(x.SignedValue)), journalId);
    }
}
