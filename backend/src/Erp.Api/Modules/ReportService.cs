using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Identity;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Modules;

public sealed class ReportService(ErpDbContext db, TimeProvider time)
{
    public async Task<PageDto<T>> PageAsync<T>(IQueryable<T> query, int page, int pageSize, CancellationToken ct)
    {
        Rules.Require(page > 0 && pageSize is > 0 and <= 100 && (long)(page - 1) * pageSize <= int.MaxValue, "invalid_pagination", "Use a positive page and pageSize between 1 and 100.");
        var total = await query.LongCountAsync(ct);
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct);
        return new(items, page, pageSize, total, time.GetUtcNow());
    }

    public IQueryable<StockDto> Inventory(Guid? productId, Guid? warehouseId) =>
        from balance in db.Set<StockBalance>().AsNoTracking()
        join product in db.Set<Product>() on balance.ProductId equals product.Id
        where (!productId.HasValue || balance.ProductId == productId) && (!warehouseId.HasValue || balance.WarehouseId == warehouseId)
        orderby balance.ProductId, balance.WarehouseId
        select new StockDto(balance.ProductId, balance.WarehouseId, balance.Quantity, balance.InventoryValue,
            balance.Quantity == 0 ? null : decimal.Round(balance.InventoryValue / balance.Quantity, 4), balance.Quantity < product.ReorderLevel, balance.Version);

    public async Task<OrderDetail> OrderAsync(Guid id, CancellationToken ct)
    {
        var order = Rules.Found(await db.Set<OrderRecord>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct));
        var lines = await db.Set<OrderLine>().Where(x => x.OrderId == id).OrderBy(x => x.Id).Select(x => new OrderLineDto(x.Id, x.ProductId, x.Quantity, x.UnitPrice, x.DemoTaxRate,
            (order.Kind == "Sales" ? db.Set<DeliveryLine>().Where(y => y.OrderLineId == x.Id).Sum(y => y.Quantity) : db.Set<ReceiptLine>().Where(y => y.OrderLineId == x.Id).Sum(y => y.Quantity))
                - db.Set<OrderReturnLine>().Where(y => y.OrderLineId == x.Id).Sum(y => y.Quantity))).ToArrayAsync(ct);
        return new(CommerceService.Dto(order), lines);
    }

    private IQueryable<JournalSummary> JournalSummaries(IQueryable<Journal> journals) =>
        from journal in journals
        orderby journal.PostedAt descending, journal.Id
        select new JournalSummary(journal.Id, journal.Reference, journal.SourceType, journal.SourceId,
            journal.PostedAt, journal.Reason, journal.ReversalOf,
            db.Set<Journal>().Where(other => other.ReversalOf == journal.Id).Select(other => (Guid?)other.Id).FirstOrDefault(),
            db.Set<JournalLine>().Where(line => line.JournalId == journal.Id).Sum(line => line.Debit),
            db.Set<JournalLine>().Where(line => line.JournalId == journal.Id).Sum(line => line.Credit));

    public Task<PageDto<JournalSummary>> JournalsAsync(Guid? sourceId, int page, int pageSize, CancellationToken ct)
    {
        var journals = db.Set<Journal>().Where(journal => !sourceId.HasValue || journal.SourceId == sourceId);
        return PageAsync(JournalSummaries(journals), page, pageSize, ct);
    }

    public async Task<JournalDetail> JournalAsync(Guid id, CancellationToken ct)
    {
        var journal = Rules.Found(await JournalSummaries(db.Set<Journal>().Where(entry => entry.Id == id)).SingleOrDefaultAsync(ct));
        var lines = await (from line in db.Set<JournalLine>()
                           join account in db.Set<Account>() on line.AccountId equals account.Id
                           where line.JournalId == id
                           orderby account.Code, line.Id
                           select new JournalPostingLine(line.Id, account.Id, account.Code, account.Name, line.Debit, line.Credit, line.CostCenter)).ToArrayAsync(ct);
        return new(journal, lines);
    }

    public async Task<object> FinanceAsync(string kind, DateTimeOffset start, DateTimeOffset end, int page, int pageSize, CancellationToken ct)
    {
        Rules.Period(start, end);
        if (kind == "TrialBalance")
        {
            var query = from line in db.Set<JournalLine>() join journal in db.Set<Journal>() on line.JournalId equals journal.Id
                join account in db.Set<Account>() on line.AccountId equals account.Id where journal.PostedAt >= start && journal.PostedAt < end
                group line by new { account.Id, account.Code, account.Name } into g orderby g.Key.Code
                select new { AccountId = g.Key.Id, g.Key.Code, g.Key.Name, Debit = g.Sum(x => x.Debit), Credit = g.Sum(x => x.Credit), Balance = g.Sum(x => x.Debit - x.Credit) };
            return await PageAsync(query, page, pageSize, ct);
        }
        if (kind == "PartnerBalances")
        {
            var query = db.Set<Partner>().OrderBy(x => x.Code).Select(partner => new { partner.Id, partner.Code, partner.Kind,
                Invoiced = db.Set<Invoice>().Where(x => x.PartnerId == partner.Id && x.CreatedAt < end).Sum(x => x.Total),
                Paid = db.Set<Payment>().Where(x => x.PartnerId == partner.Id && x.CreatedAt < end).Sum(x => x.Amount),
                Allocated = (from a in db.Set<Allocation>() join p in db.Set<Payment>() on a.PaymentId equals p.Id where p.PartnerId == partner.Id && p.CreatedAt < end select a.Amount).Sum(),
                Credited = db.Set<CreditNote>().Where(x => x.PartnerId == partner.Id && x.CreatedAt < end).Sum(x => x.Total) });
            return await PageAsync(query, page, pageSize, ct);
        }
        Rules.Require(kind == "CashMovements", "invalid_report_kind", "Choose TrialBalance, PartnerBalances or CashMovements.");
        return await PageAsync(db.Set<Payment>().Where(x => x.CreatedAt >= start && x.CreatedAt < end).OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.PartnerId, x.CashAccountId, x.Amount, x.JournalId, x.CreatedAt }), page, pageSize, ct);
    }

    public async Task<object> DashboardAsync(ActorDto actor, CancellationToken ct)
    {
        var data = new Dictionary<string, object>();
        if (actor.Permissions.Intersect([Capabilities.Master, Capabilities.StockRead]).Any())
            data["inventory"] = new { products = await db.Set<Product>().CountAsync(x => x.Active, ct), warehouses = await db.Set<Warehouse>().CountAsync(x => x.Active, ct) };
        if (actor.Permissions.Contains(Capabilities.CommercialSummary))
            data["commerce"] = new { pendingPurchases = await db.Set<OrderRecord>().CountAsync(x => x.Status == "PendingApproval", ct), openSales = await db.Set<OrderRecord>().CountAsync(x => x.Kind == "Sales" && x.Status == "Confirmed", ct) };
        if (actor.Permissions.Intersect([Capabilities.FinanceRead, Capabilities.FinanceSummary]).Any())
            data["finance"] = new { invoiceCount = await db.Set<Invoice>().CountAsync(ct), invoiced = await db.Set<Invoice>().SumAsync(x => x.Total, ct), paymentCount = await db.Set<Payment>().CountAsync(ct) };
        if (actor.Permissions.Intersect([Capabilities.ProductionRead, Capabilities.ProductionSummary]).Any())
            data["production"] = new { plannedBatches = await db.Set<ProductionOrder>().CountAsync(x => x.Status == "Planned", ct), completedBatches = await db.Set<ProductionOrder>().CountAsync(x => x.Status == "Completed", ct) };
        if (actor.Permissions.Contains(Capabilities.Hr))
            data["humanResources"] = new { activeEmployees = await db.Set<Employee>().CountAsync(x => x.Active, ct), pendingLeave = await db.Set<LeaveRequest>().CountAsync(x => x.Status == "Pending", ct) };
        return new { summaries = data, queriedAtUtc = time.GetUtcNow() };
    }

    public async Task<IndicatorDto[]> IndicatorsAsync(ActorDto actor, DateTimeOffset start, DateTimeOffset end, Guid? productionOrderId, Guid? warehouseId, Guid? legId,
        Guid? deliveryId, Guid? receiptId, Guid? movementId, string? convertToUnit, CancellationToken ct)
    {
        Rules.Period(start, end);
        Rules.Require(new[] { productionOrderId, warehouseId, legId, deliveryId, receiptId, movementId }.Count(x => x.HasValue) <= 1, "invalid_indicator_scope", "Choose at most one scope.");
        if (!actor.Permissions.Contains(Capabilities.EnergyRead))
            Rules.Require(productionOrderId.HasValue && actor.Permissions.Contains(Capabilities.EnergyBatch) ||
                (warehouseId.HasValue || legId.HasValue || deliveryId.HasValue || receiptId.HasValue || movementId.HasValue) && actor.Permissions.Contains(Capabilities.EnergyWarehouse),
                "permission_denied", "Choose an energy scope permitted by your role.", 403);
        var query = db.Set<EnergyObservation>().AsNoTracking().Where(x => x.StartAt >= start && x.EndAt <= end && !db.Set<EnergyObservation>().Any(y => y.SupersedesId == x.Id));
        decimal? denominator = null; string? outputUnit = null; decimal numeratorShare = 1;
        var shipment = deliveryId.HasValue || receiptId.HasValue || movementId.HasValue;
        IQueryable<TransportShare>? sharesQuery = null;
        if (shipment)
        {
            sharesQuery = db.Set<TransportShare>().Where(x => deliveryId.HasValue ? x.DeliveryId == deliveryId : receiptId.HasValue ? x.ReceiptId == receiptId : x.MovementId == movementId);
            var legIds = await sharesQuery.Select(x => x.LegId).Distinct().ToArrayAsync(ct);
            var scopeFragments = legIds.Select(id => JsonSerializer.Serialize(new { scope = new { legIds = new[] { id.ToString() } } })).ToArray();
            query = query.Where(x => scopeFragments.Any(fragment => EF.Functions.JsonContains(x.SourceMetadata, fragment)));
            var shareUnits = await sharesQuery.Select(x => new { x.TransportedUnits, x.Unit }).Distinct().ToArrayAsync(ct);
            if (shareUnits.Length == 1 && shareUnits[0].TransportedUnits is > 0 && shareUnits[0].Unit is not null)
                (denominator, outputUnit) = (shareUnits[0].TransportedUnits, shareUnits[0].Unit);
        }
        else if (productionOrderId.HasValue || warehouseId.HasValue || legId.HasValue)
        {
            var scope = productionOrderId.HasValue ? new Dictionary<string, string[]> { ["productionOrderIds"] = [productionOrderId.Value.ToString()] }
                : warehouseId.HasValue ? new Dictionary<string, string[]> { ["warehouseIds"] = [warehouseId.Value.ToString()] }
                : new Dictionary<string, string[]> { ["legIds"] = [legId!.Value.ToString()] };
            var scopeJson = JsonSerializer.Serialize(new { scope });
            query = query.Where(x => EF.Functions.JsonContains(x.SourceMetadata, scopeJson));
            if (productionOrderId.HasValue)
            {
                var batch = Rules.Found(await db.Set<ProductionOrder>().FindAsync([productionOrderId.Value], ct));
                var recipe = Rules.Found(await db.Set<Recipe>().FindAsync([batch.BomId], ct));
                outputUnit = Rules.Found(await db.Set<Product>().FindAsync([recipe.ProductId], ct)).Unit;
                if (batch.Status == "Completed" && batch.Accepted > 0) denominator = batch.Accepted;
            }
            if (legId.HasValue)
            {
                var shares = await db.Set<TransportShare>().Where(x => x.LegId == legId.Value).ToArrayAsync(ct);
                if (shares.Length > 0 && shares.All(x => x.TransportedUnits is > 0 && x.Unit is not null) && shares.Select(x => x.Unit).Distinct().Count() == 1)
                {
                    denominator = shares.Sum(x => x.TransportedUnits!.Value); outputUnit = shares[0].Unit; numeratorShare = shares.Sum(x => x.Share);
                }
            }
        }
        var scoped = productionOrderId.HasValue || warehouseId.HasValue || legId.HasValue;
        var amounts = query.Select(x => new
        {
            Observation = x,
            Quantity = x.Quantity == null ? (decimal?)null : shipment
                ? db.Set<EnergyAllocation>().Where(a => a.ObservationId == x.Id).SelectMany(a => sharesQuery!.Where(s => s.LegId == a.LegId).Select(s => a.Quantity * s.Share)).Sum()
                : scoped ? db.Set<EnergyAllocation>().Where(a => a.ObservationId == x.Id && (productionOrderId.HasValue ? a.ProductionOrderId == productionOrderId : warehouseId.HasValue ? a.WarehouseId == warehouseId : a.LegId == legId)).Sum(a => a.Quantity) : x.Quantity
        });
        var grouped = from value in amounts
            join factor in db.Set<EnergyFactor>() on value.Observation.FactorId equals factor.Id into factors
            from factor in factors.DefaultIfEmpty()
            let requiresFactor = convertToUnit != null && convertToUnit != value.Observation.Unit
            let quantity = requiresFactor ? factor != null && factor.ToUnit == convertToUnit ? value.Quantity * factor.Factor : null : value.Quantity
            group new { Quantity = quantity, OriginalQuantity = value.Quantity, MissingFactor = requiresFactor && (factor == null || factor.ToUnit != convertToUnit) }
                by new { value.Observation.Carrier, Unit = convertToUnit ?? value.Observation.Unit } into g
            select new { g.Key.Carrier, g.Key.Unit, Known = g.Count(x => x.OriginalQuantity.HasValue), Unknown = g.Count(x => !x.OriginalQuantity.HasValue),
                Missing = g.Count(x => x.MissingFactor), Quantity = g.Sum(x => x.Quantity) };
        var totals = await grouped.ToArrayAsync(ct);
        var results = new List<IndicatorDto>();
        foreach (var value in totals)
        {
            var ids = await query.Where(x => x.Carrier == value.Carrier && (convertToUnit != null || x.Unit == value.Unit)).OrderBy(x => x.Id).Select(x => x.Id).Take(101).ToArrayAsync(ct);
            var unavailable = value.Unknown > 0 || value.Missing > 0;
            results.Add(new(value.Carrier, value.Unit, unavailable ? null : value.Quantity,
                !unavailable && denominator is > 0 ? decimal.Round(value.Quantity!.Value * numeratorShare / denominator.Value, 4, MidpointRounding.AwayFromZero) : null,
                outputUnit, value.Known, value.Unknown, unavailable ? "Unknown evidence or missing documented conversion factor." : denominator is not > 0 ? "No positive compatible output/shipment denominator for this scope." : null,
                ids.Take(100).ToArray(), ids.Length > 100, time.GetUtcNow(), value.Missing));
        }
        return results.ToArray();
    }
}
