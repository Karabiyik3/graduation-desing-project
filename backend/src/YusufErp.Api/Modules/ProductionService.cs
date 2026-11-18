using Microsoft.EntityFrameworkCore;
using YusufErp.Api.Domain;
using YusufErp.Api.Persistence;
using YusufErp.Contracts.Erp;

namespace YusufErp.Api.Modules;

public sealed class ProductionService(ErpDbContext db, InventoryService inventory, FinanceService finance)
{
    public async Task<EntityResult> RecipeAsync(RecipeInput input, CancellationToken ct)
    {
        Rules.Items(input.Components); Rules.Distinct(input.Components.Select(x => x.ProductId));
        Rules.Nonnegative(input.LaborPerUnit); Rules.Nonnegative(input.OverheadPerUnit);
        var product = Rules.Found(await db.Set<Product>().FindAsync([input.ProductId], ct));
        Rules.Require(product.Active, "inactive_product", "The finished product is inactive.");
        var recipe = new Recipe { ProductId = product.Id, RecipeVersion = Rules.Text(input.Version, 40), LaborPerUnit = input.LaborPerUnit, OverheadPerUnit = input.OverheadPerUnit, Active = true };
        foreach (var item in input.Components)
        {
            Rules.Positive(item.QuantityPerUnit);
            Rules.Require(item.ProductId != product.Id, "self_referencing_recipe", "A recipe cannot consume its own finished product.");
            var component = Rules.Found(await db.Set<Product>().FindAsync([item.ProductId], ct));
            Rules.Require(component.Active, "inactive_component", "The component is inactive.");
            db.Add(new RecipeComponent { BomId = recipe.Id, ComponentId = component.Id, QuantityPerUnit = item.QuantityPerUnit });
        }
        db.Add(recipe); await db.SaveChangesAsync(ct); return new(recipe.Id);
    }

    public async Task<MaterialRequirement[]> RequirementsAsync(Guid recipeId, Guid warehouseId, decimal quantity, CancellationToken ct)
    {
        Rules.Positive(quantity);
        var recipe = Rules.Found(await db.Set<Recipe>().FindAsync([recipeId], ct));
        Rules.Require(recipe.Active, "inactive_recipe", "The recipe is inactive.");
        var warehouse = Rules.Found(await db.Set<Warehouse>().FindAsync([warehouseId], ct));
        Rules.Require(warehouse.Active, "inactive_warehouse", "The warehouse is inactive.");
        var stock = db.Set<StockBalance>().Where(balance => balance.WarehouseId == warehouseId);
        var rows = await (from component in db.Set<RecipeComponent>()
                          where component.BomId == recipeId
                          join balance in stock on component.ComponentId equals balance.ProductId into balances
                          from balance in balances.DefaultIfEmpty()
                          orderby component.ComponentId
                          select new { component.ComponentId, component.QuantityPerUnit,
                              Quantity = (decimal?)balance.Quantity ?? 0m,
                              Value = (decimal?)balance.InventoryValue ?? 0m }).ToArrayAsync(ct);

        var result = new List<MaterialRequirement>();
        foreach (var row in rows)
        {
            var required = quantity * row.QuantityPerUnit;
            Rules.Precision(required);
            // Price the entire requirement, including a shortage, at the warehouse average.
            decimal? plannedCost = row.Quantity > 0 ? Rules.Money(required * row.Value / row.Quantity) : null;
            result.Add(new(row.ComponentId, required, row.Quantity, Math.Max(0m, required - row.Quantity), plannedCost));
        }
        return result.ToArray();
    }

    public async Task<PlanResult> PlanAsync(PlanInput input, CancellationToken ct)
    {
        var requirements = await RequirementsAsync(input.RecipeId, input.WarehouseId, input.Quantity, ct);
        var order = new ProductionOrder { Number = Rules.Text(input.Number, 80), BomId = input.RecipeId, WarehouseId = input.WarehouseId, Planned = input.Quantity, Status = "Planned" };
        db.Add(order); await db.SaveChangesAsync(ct); return new(order.Id, order.Version, requirements);
    }

    public async Task<CompletionResult> CompleteAsync(Guid id, CompletionInput input, Guid requestId, CancellationToken ct)
    {
        Rules.Items(input.Consumption); Rules.Distinct(input.Consumption.Select(x => x.ProductId));
        Rules.Positive(input.Accepted); Rules.Nonnegative(input.Rejected);
        await db.LockAsync<ProductionOrder>([id], ct);
        var order = Rules.Found(await db.Set<ProductionOrder>().FindAsync([id], ct)); Rules.Version(order.Version, input.ExpectedVersion);
        Rules.Require(order.Status == "Planned", "batch_already_completed", "Only a planned batch can be completed.", 409);
        Rules.Require(input.Accepted + input.Rejected == order.Planned, "inconsistent_output", "Accepted plus rejected output must equal the planned batch quantity.");
        var recipe = Rules.Found(await db.Set<Recipe>().FindAsync([order.BomId], ct));
        var components = await db.Set<RecipeComponent>().Where(x => x.BomId == recipe.Id).ToArrayAsync(ct);
        Rules.Require(input.Consumption.Select(x => x.ProductId).Order().SequenceEqual(components.Select(x => x.ComponentId).Order()), "invalid_consumption", "Provide actual quantities for exactly the captured recipe components.");
        var allProducts = input.Consumption.Select(x => x.ProductId).Append(recipe.ProductId).OrderBy(x => x.ToString("N"), StringComparer.Ordinal);
        foreach (var productId in allProducts)
        {
            var key = $"stock:{productId:N}:{order.WarehouseId:N}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        }
        var changes = new List<StockChange>(); decimal materialCost = 0;
        foreach (var item in input.Consumption)
        {
            Rules.Positive(item.Quantity);
            var balance = Rules.Found(await db.Set<StockBalance>().SingleOrDefaultAsync(x => x.ProductId == item.ProductId && x.WarehouseId == order.WarehouseId, ct));
            var cost = Rules.IssueValue(item.Quantity, balance.Quantity, balance.InventoryValue); materialCost += cost;
            changes.Add(new(item.ProductId, order.WarehouseId, -item.Quantity, -cost));
        }
        var labor = Rules.Money(order.Planned * recipe.LaborPerUnit); var overhead = Rules.Money(order.Planned * recipe.OverheadPerUnit);
        var total = materialCost + labor + overhead;
        changes.Add(new(recipe.ProductId, order.WarehouseId, input.Accepted, total));
        var posting = await inventory.PostAsync("Production", "Production", id, requestId, changes.ToArray(), "Completed synthetic production batch", ct);
        foreach (var item in input.Consumption)
            db.Add(new ProductionConsumption { ProductionOrderId = id, ProductId = item.ProductId,
                PlannedQuantity = components.Single(x => x.ComponentId == item.ProductId).QuantityPerUnit * order.Planned,
                ActualQuantity = item.Quantity, MovementLineId = posting.Lines.Single(x => x.ProductId == item.ProductId && x.SignedQuantity < 0).Id });
        // All inventory uses the same control account; material debit/credit legs remain explicit.
        var inv = await finance.AccountAsync("INVENTORY", ct);
        var journal = await finance.PostAsync("Production", id, requestId,
            [new(inv, total, 0), new(inv, 0, materialCost), new(await finance.AccountAsync("LABOR_CLEARING", ct), 0, labor), new(await finance.AccountAsync("OVERHEAD_CLEARING", ct), 0, overhead)], "Synthetic production costs", ct);
        order.Accepted = input.Accepted; order.Rejected = input.Rejected; order.TotalCost = total;
        order.Status = "Completed"; order.MovementId = posting.Movement.Id; order.JournalId = journal.Id;
        await db.SaveChangesAsync(ct);
        return new(id, posting.Movement.Id, journal.Id, total, decimal.Round(total / input.Accepted, 4, MidpointRounding.AwayFromZero), order.Version);
    }
}
