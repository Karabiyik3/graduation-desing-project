using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YusufErp.Api.Domain;
using YusufErp.Api.Identity;
using YusufErp.Api.Persistence;
using YusufErp.Contracts.Erp;

namespace YusufErp.Api.Modules;

public sealed class SustainabilityService(ErpDbContext db)
{
    public async Task<EntityResult> FactorAsync(FactorInput input, CancellationToken ct)
    {
        Rules.Require(input.Factor > 0, "invalid_factor", "A factor must be positive."); Rules.Precision(input.Factor, 8);
        Rules.Require(input.ValidTo is null || input.ValidTo >= input.ValidFrom, "invalid_factor_period", "Factor validity must be ordered.");
        var factor = new EnergyFactor { Carrier = Rules.Text(input.Carrier, 30), FromUnit = Rules.Text(input.FromUnit, 20), ToUnit = Rules.Text(input.ToUnit, 20),
            Factor = input.Factor, Source = Rules.Text(input.Source, 500), FactorVersion = Rules.Text(input.Version, 40), ValidFrom = input.ValidFrom, ValidTo = input.ValidTo };
        Rules.Require(factor.FromUnit != factor.ToUnit, "invalid_factor_units", "Conversion must name different source and target units.");
        db.Add(factor); await db.SaveChangesAsync(ct); return new(factor.Id);
    }

    public async Task<EntityResult> ObservationAsync(ObservationInput input, ActorDto actor, CancellationToken ct)
    {
        Rules.Period(input.StartAt, input.EndAt);
        Rules.Require(input.Carrier == "Electricity" && input.Unit == "kWh" || input.Carrier == "Fuel" && input.Unit == "L", "invalid_energy_unit", "Use Electricity/kWh or Fuel/L; conversions require a documented factor.");
        Rules.Require(input.EvidenceStatus is "Measured" or "Estimated" or "Unknown", "invalid_evidence", "Choose Measured, Estimated or Unknown.");
        Rules.Require(input.Allocations is { Length: > 0 and <= 100 }, "scope_required", "Provide at least one explicit scope target.");
        var quantity = input.Quantity;
        if (input.OpeningReading.HasValue || input.ClosingReading.HasValue)
        {
            Rules.Require(input.Carrier == "Electricity" && input.OpeningReading.HasValue && input.ClosingReading.HasValue && input.Quantity is null && input.EvidenceStatus == "Measured", "invalid_meter_readings", "Use a matching pair of measured electricity readings without a second quantity.");
            Rules.Nonnegative(input.OpeningReading!.Value); Rules.Nonnegative(input.ClosingReading!.Value);
            quantity = input.ClosingReading - input.OpeningReading;
        }
        Rules.Require(input.EvidenceStatus == "Unknown" ? quantity is null : quantity is >= 0, "invalid_energy_quantity", "Unknown must have no quantity; known evidence needs a nonnegative quantity.");
        if (quantity.HasValue) Rules.Nonnegative(quantity.Value);
        Rules.Distinct(input.Allocations.Select(x => (x.ProductionOrderId, x.WarehouseId, x.LegId)));
        foreach (var target in input.Allocations)
        {
            Rules.ExactlyOne(target.ProductionOrderId, target.WarehouseId, target.LegId);
            Rules.Text(target.Basis, 160); Rules.Nonnegative(target.Quantity);
            Rules.Require(quantity.HasValue || target.Quantity == 0, "unknown_allocation", "Unknown evidence keeps scope metadata without assigning a numeric quantity.");
            await ValidateTargetAsync(target, actor, ct);
        }
        Rules.Require(input.Allocations.Sum(x => x.Quantity) <= (quantity ?? 0), "excess_energy_allocation", "Allocated quantities exceed the source.");
        if (input.FactorId.HasValue)
        {
            var factor = Rules.Found(await db.Set<EnergyFactor>().FindAsync([input.FactorId.Value], ct));
            Rules.Require(factor.Carrier == input.Carrier && factor.FromUnit == input.Unit && DateOnly.FromDateTime(input.StartAt.UtcDateTime) >= factor.ValidFrom &&
                (factor.ValidTo is null || DateOnly.FromDateTime(input.EndAt.UtcDateTime) <= factor.ValidTo), "invalid_factor", "The factor does not cover the carrier, source unit or observation interval.");
        }
        if (input.SupersedesId.HasValue)
        {
            await db.LockAsync<EnergyObservation>([input.SupersedesId.Value], ct);
            var previous = Rules.Found(await db.Set<EnergyObservation>().FindAsync([input.SupersedesId.Value], ct)); Rules.Version(previous.Version, input.ExpectedSourceVersion);
            Rules.Require(input.EvidenceStatus == "Measured" && previous.EvidenceStatus is "Estimated" or "Unknown" && previous.Carrier == input.Carrier && previous.Unit == input.Unit &&
                previous.StartAt == input.StartAt && previous.EndAt == input.EndAt && !await db.Set<EnergyObservation>().AnyAsync(x => x.SupersedesId == previous.Id, ct),
                "invalid_supersession", "A measured replacement must reference active estimated/unknown evidence for the same interval and unit.", 409);
            var oldScope = JsonDocument.Parse(previous.SourceMetadata).RootElement.GetProperty("scope").GetRawText();
            Rules.Require(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(oldScope), JsonSerializer.SerializeToNode(Scope(input.Allocations))), "replacement_scope_changed", "A replacement must retain the exact source scope.", 409);
        }
        else
        {
            foreach (var target in input.Allocations)
            {
                var scope = target.ProductionOrderId.HasValue ? new Dictionary<string, string[]> { ["productionOrderIds"] = [target.ProductionOrderId.Value.ToString()] }
                    : target.WarehouseId.HasValue ? new Dictionary<string, string[]> { ["warehouseIds"] = [target.WarehouseId.Value.ToString()] }
                    : new Dictionary<string, string[]> { ["legIds"] = [target.LegId!.Value.ToString()] };
                var scopeJson = JsonSerializer.Serialize(new { scope });
                var overlaps = await db.Set<EnergyObservation>().AnyAsync(x => x.Carrier == input.Carrier && x.Unit == input.Unit && x.StartAt < input.EndAt && x.EndAt > input.StartAt &&
                    !db.Set<EnergyObservation>().Any(y => y.SupersedesId == x.Id) && EF.Functions.JsonContains(x.SourceMetadata, scopeJson), ct);
                Rules.Require(!overlaps, "overlapping_energy_source", "An active source already covers this scope/interval. Link a measured replacement instead.", 409);
            }
        }
        var observation = new EnergyObservation { Carrier = input.Carrier, Unit = input.Unit, Quantity = quantity, StartAt = input.StartAt, EndAt = input.EndAt, EvidenceStatus = input.EvidenceStatus,
            SourceKey = Rules.Text(input.SourceKey, 120), SupersedesId = input.SupersedesId, FactorId = input.FactorId,
            SourceMetadata = JsonSerializer.Serialize(new { scope = Scope(input.Allocations), evidence = Rules.Text(input.SourceMetadata, 1000), input.OpeningReading, input.ClosingReading }) };
        db.Add(observation);
        foreach (var target in input.Allocations.Where(x => x.Quantity > 0))
            db.Add(new EnergyAllocation { ObservationId = observation.Id, ProductionOrderId = target.ProductionOrderId, WarehouseId = target.WarehouseId, LegId = target.LegId, Quantity = target.Quantity, Basis = target.Basis });
        await db.SaveChangesAsync(ct); return new(observation.Id);
    }

    private static object Scope(EnergyTarget[] targets) => new
    {
        productionOrderIds = targets.Where(x => x.ProductionOrderId.HasValue).Select(x => x.ProductionOrderId!.Value.ToString()).Order().ToArray(),
        warehouseIds = targets.Where(x => x.WarehouseId.HasValue).Select(x => x.WarehouseId!.Value.ToString()).Order().ToArray(),
        legIds = targets.Where(x => x.LegId.HasValue).Select(x => x.LegId!.Value.ToString()).Order().ToArray()
    };

    private async Task ValidateTargetAsync(EnergyTarget target, ActorDto actor, CancellationToken ct)
    {
        if (target.ProductionOrderId.HasValue)
        {
            Rules.Require(actor.Permissions.Contains(Capabilities.EnergyBatch), "permission_denied", "Batch energy recording is not permitted.", 403);
            Rules.Found(await db.Set<ProductionOrder>().FindAsync([target.ProductionOrderId.Value], ct));
        }
        else
        {
            Rules.Require(actor.Permissions.Contains(Capabilities.EnergyWarehouse), "permission_denied", "Warehouse/transport energy recording is not permitted.", 403);
            if (target.WarehouseId.HasValue) Rules.Found(await db.Set<Warehouse>().FindAsync([target.WarehouseId.Value], ct));
            if (target.LegId.HasValue) Rules.Found(await db.Set<TransportLeg>().FindAsync([target.LegId.Value], ct));
        }
    }

    public async Task<TransportResult> TransportAsync(TransportInput input, CancellationToken ct)
    {
        Rules.Period(input.StartAt, input.EndAt); Rules.Items(input.Shares);
        Rules.Distinct(input.Shares.Select(x => (x.DeliveryId, x.ReceiptId, x.MovementId)));
        if (input.DistanceKm.HasValue) Rules.Nonnegative(input.DistanceKm.Value);
        if (input.RateLPer100Km.HasValue) Rules.Nonnegative(input.RateLPer100Km.Value);
        if (input.ActualFuelLitres.HasValue) Rules.Nonnegative(input.ActualFuelLitres.Value);
        var leg = new TransportLeg { Reference = Rules.Text(input.Reference, 80), Mode = Rules.Text(input.Mode, 40), StartAt = input.StartAt, EndAt = input.EndAt,
            DistanceKm = input.DistanceKm, RateLitresPer100Km = input.RateLPer100Km, SourceMetadata = JsonSerializer.Serialize(new { evidence = Rules.Text(input.SourceMetadata, 1000) }) };
        var fuel = input.ActualFuelLitres ?? (input.DistanceKm.HasValue && input.RateLPer100Km.HasValue ? decimal.Round(input.DistanceKm.Value * input.RateLPer100Km.Value / 100, 4, MidpointRounding.AwayFromZero) : (decimal?)null);
        if (fuel.HasValue) Rules.Nonnegative(fuel.Value);
        var status = input.ActualFuelLitres.HasValue ? "Measured" : fuel.HasValue ? "Estimated" : "Unknown";
        Rules.Require(input.Shares.Sum(x => x.Share) <= 1, "excess_transport_shares", "Shipment shares exceed one journey.");
        foreach (var share in input.Shares)
        {
            Rules.ExactlyOne(share.DeliveryId, share.ReceiptId, share.MovementId); Rules.Precision(share.Share, 6);
            Rules.Require(share.Share > 0 && share.Share <= 1, "invalid_transport_share", "Each share must be greater than zero and at most one.");
            var shipment = await ShipmentQuantityAsync(share, ct);
            if (share.TransportedUnits.HasValue)
                Rules.Require(shipment.Unit is not null && share.Unit == shipment.Unit && share.TransportedUnits == shipment.Quantity, "invalid_transport_units", "Transported units must match the compatible recorded shipment quantity and unit.");
            else Rules.Require(share.Unit is null, "invalid_transport_units", "A unit requires its compatible transported quantity.");
            db.Add(new TransportShare { LegId = leg.Id, DeliveryId = share.DeliveryId, ReceiptId = share.ReceiptId, MovementId = share.MovementId,
                Share = share.Share, Basis = Rules.Text(share.Basis, 160), TransportedUnits = share.TransportedUnits, Unit = share.Unit });
        }
        db.Add(leg);
        var targets = new[] { new EnergyTarget(null, null, leg.Id, fuel ?? 0, "One journey total") };
        var observation = new EnergyObservation { Carrier = "Fuel", Unit = "L", Quantity = fuel, StartAt = input.StartAt, EndAt = input.EndAt, EvidenceStatus = status, SourceKey = $"transport:{leg.Id:D}",
            SourceMetadata = JsonSerializer.Serialize(new { scope = Scope(targets), evidence = input.SourceMetadata, input.DistanceKm, input.RateLPer100Km, input.ActualFuelLitres }) };
        db.Add(observation);
        if (fuel is > 0) db.Add(new EnergyAllocation { ObservationId = observation.Id, LegId = leg.Id, Quantity = fuel.Value, Basis = "One journey total" });
        await db.SaveChangesAsync(ct); return new(leg.Id, observation.Id, fuel, status);
    }

    private async Task<(decimal Quantity, string? Unit)> ShipmentQuantityAsync(TransportShareInput share, CancellationToken ct)
    {
        Guid movementId;
        if (share.DeliveryId.HasValue) movementId = Rules.Found(await db.Set<Delivery>().FindAsync([share.DeliveryId.Value], ct)).MovementId;
        else if (share.ReceiptId.HasValue) movementId = Rules.Found(await db.Set<Receipt>().FindAsync([share.ReceiptId.Value], ct)).MovementId;
        else
        {
            var movement = Rules.Found(await db.Set<StockMovement>().FindAsync([share.MovementId!.Value], ct));
            Rules.Require(movement.Kind == "Transfer", "invalid_transport_source", "An internal shipment must reference a warehouse transfer.");
            movementId = movement.Id;
        }
        var lines = await (from line in db.Set<StockLine>() join product in db.Set<Product>() on line.ProductId equals product.Id
            where line.MovementId == movementId && (share.MovementId == null || line.SignedQuantity > 0) select new { line.SignedQuantity, product.Unit }).ToArrayAsync(ct);
        var units = lines.Select(x => x.Unit).Distinct().ToArray();
        return (lines.Sum(x => Math.Abs(x.SignedQuantity)), units.Length == 1 ? units[0] : null);
    }
}
