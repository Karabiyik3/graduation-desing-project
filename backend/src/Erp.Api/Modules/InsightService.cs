using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Erp.Api.Domain;
using Erp.Api.Identity;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Modules;

/// <summary>Demo thresholds for B17 anomaly rules (section "Insights"). Business rules, not AI success metrics.</summary>
public sealed class InsightOptions
{
    public const string SectionName = "Insights";
    public decimal PriceDeviation { get; set; } = 0.30m;
    public int PriceLookbackDays { get; set; } = 180;
    public int DuplicateInvoiceDays { get; set; } = 14;
    public decimal ScrapTolerance { get; set; } = 0.05m;
    public int CoverTargetDays { get; set; } = 30;
}

/// <summary>
/// B16 forecasts and B17 anomaly/audit reads. Everything here is a deterministic calculation over posted ERP
/// records; the AI layer may only explain the returned figures. Callers enforce the capability first.
/// </summary>
public sealed class InsightService(ErpDbContext db, TimeProvider time, IOptions<InsightOptions> options)
{
    private readonly InsightOptions _opt = options.Value;

    public static readonly string[] PriceReaders = [Capabilities.Purchase, Capabilities.PurchaseDraft, Capabilities.Approve, Capabilities.CommercialSummary, Capabilities.FinanceRead, Capabilities.FinanceSummary];
    public static readonly string[] InvoiceReaders = [Capabilities.FinanceRead, Capabilities.FinanceSummary];
    public static readonly string[] ProductionReaders = [Capabilities.Production, Capabilities.ProductionRead, Capabilities.ProductionSummary];
    public static readonly string[] AnyAnomalyReader = [.. PriceReaders.Union(InvoiceReaders).Union(ProductionReaders)];

    public async Task<StockForecastDto> StockForecastAsync(int windowDays, CancellationToken ct)
    {
        Rules.Require(windowDays is >= 7 and <= 180, "invalid_window", "Choose a window between 7 and 180 days.");
        var now = time.GetUtcNow();
        var since = now.AddDays(-windowDays);
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        var balances = await (from b in db.Set<StockBalance>()
                              join p in db.Set<Product>() on b.ProductId equals p.Id
                              join w in db.Set<Warehouse>() on b.WarehouseId equals w.Id
                              where p.Active && w.Active
                              select new { b.ProductId, p.Code, p.Name, p.ReorderLevel, b.WarehouseId, WarehouseCode = w.Code, b.Quantity }).ToListAsync(ct);
        var outflow = await (from l in db.Set<StockLine>()
                             join m in db.Set<StockMovement>() on l.MovementId equals m.Id
                             where m.PostedAt >= since && l.SignedQuantity < 0
                             group l by new { l.ProductId, l.WarehouseId } into g
                             select new { g.Key.ProductId, g.Key.WarehouseId, Quantity = -g.Sum(x => x.SignedQuantity) }).ToListAsync(ct);
        var used = outflow.ToDictionary(x => (x.ProductId, x.WarehouseId), x => x.Quantity);
        var purchases = await (from ol in db.Set<OrderLine>()
                               join o in db.Set<OrderRecord>() on ol.OrderId equals o.Id
                               join p in db.Set<Partner>() on o.PartnerId equals p.Id
                               where o.Kind == "Purchase" && (o.Status == "Approved" || o.Status == "Fulfilled")
                               orderby o.CreatedAt descending
                               select new { ol.ProductId, o.PartnerId, p.Code, ol.UnitPrice }).ToListAsync(ct);
        var lastPurchase = purchases.GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => g.First());

        var rows = balances.Select(b =>
        {
            var daily = Math.Round(used.GetValueOrDefault((b.ProductId, b.WarehouseId)) / windowDays, 3);
            decimal? cover = daily > 0 ? Math.Round(b.Quantity / daily, 1) : null;
            DateOnly? stockout = cover is { } c ? today.AddDays((int)Math.Floor(c)) : null;
            var status = b.Quantity <= 0 ? "Out" : b.Quantity <= b.ReorderLevel || cover < 7 ? "Critical" : cover < _opt.CoverTargetDays ? "Watch" : "OK";
            var suggested = Math.Max(0, Math.Ceiling(daily * _opt.CoverTargetDays + b.ReorderLevel - b.Quantity));
            var supplier = lastPurchase.GetValueOrDefault(b.ProductId);
            return new StockForecastRow(b.ProductId, b.Code, b.Name, b.WarehouseId, b.WarehouseCode, b.Quantity, b.ReorderLevel, daily, cover, stockout, status,
                status == "OK" ? 0 : suggested, supplier?.PartnerId, supplier?.Code, supplier?.UnitPrice);
        }).OrderBy(r => Array.IndexOf(StatusOrder, r.Status)).ThenBy(r => r.DaysOfCover ?? decimal.MaxValue).ThenBy(r => r.ProductCode).ToArray();

        return new(now, windowDays, _opt.CoverTargetDays,
            $"Average daily use = outbound quantity in the last {windowDays} days / {windowDays}. Days of cover = on hand / average daily use. " +
            $"Critical: at or below reorder level or under 7 days; Watch: under {_opt.CoverTargetDays} days. Suggested quantity covers {_opt.CoverTargetDays} days plus the reorder level. " +
            "Supplier and price come from the latest approved purchase of the product.", rows);
    }

    private static readonly string[] StatusOrder = ["Out", "Critical", "Watch", "OK"];

    public async Task<CashFlowDto> CashFlowAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var cashAccounts = db.Set<Account>().Where(a => a.Kind == "Cash").Select(a => a.Id);
        var opening = await db.Set<JournalLine>().Where(l => cashAccounts.Contains(l.AccountId)).SumAsync(l => (decimal?)(l.Debit - l.Credit), ct) ?? 0;
        var invoices = await db.Set<Invoice>().Select(i => new
        {
            i.Kind, i.Total, i.DueDate, i.CreatedAt,
            Paid = db.Set<Allocation>().Where(a => a.InvoiceId == i.Id).Sum(a => (decimal?)a.Amount) ?? 0,
            Credited = db.Set<CreditNote>().Where(n => n.InvoiceId == i.Id).Sum(n => (decimal?)n.Total) ?? 0,
        }).ToListAsync(ct);

        var open = invoices.Select(i => new
        {
            Receivable = i.Kind == "Sale",
            Outstanding = i.Total - i.Paid - i.Credited,
            Days = (i.DueDate ?? DateOnly.FromDateTime(i.CreatedAt.UtcDateTime).AddDays(30)).DayNumber - today.DayNumber,
        }).Where(i => i.Outstanding > 0).ToList();

        var buckets = new List<CashFlowBucket>();
        var balance = opening;
        var previous = int.MinValue;
        foreach (var limit in new[] { 30, 60, 90 })
        {
            // Overdue items are assumed to settle in the first window and are also reported separately.
            var lower = previous;
            var inWindow = open.Where(i => i.Days > lower && i.Days <= limit).ToList();
            var receivables = inWindow.Where(i => i.Receivable).Sum(i => i.Outstanding);
            var payables = inWindow.Where(i => !i.Receivable).Sum(i => i.Outstanding);
            balance += receivables - payables;
            buckets.Add(new(limit, receivables, payables, receivables - payables, balance, inWindow.Count(i => i.Receivable), inWindow.Count(i => !i.Receivable)));
            previous = limit;
        }
        return new(now, opening,
            open.Where(i => i.Receivable && i.Days < 0).Sum(i => i.Outstanding), open.Where(i => !i.Receivable && i.Days < 0).Sum(i => i.Outstanding),
            open.Where(i => i.Receivable && i.Days > 90).Sum(i => i.Outstanding), open.Where(i => !i.Receivable && i.Days > 90).Sum(i => i.Outstanding),
            "Opening cash = posted balance of Cash/Bank accounts. Each window adds open sales invoices and subtracts open purchase invoices by due date " +
            "(invoice total less allocations and credit notes, missing due date = invoice date + 30 days). Overdue items count in the first window. No sales or purchase forecast is assumed.",
            [.. buckets]);
    }

    public async Task<AnomalyDto[]> AnomaliesAsync(ActorDto actor, Guid? sourceId, CancellationToken ct)
    {
        var result = new List<AnomalyDto>();
        bool Has(string[] any) => any.Any(actor.Permissions.Contains);
        var now = time.GetUtcNow();

        if (Has(PriceReaders))
        {
            var since = now.AddDays(-_opt.PriceLookbackDays);
            var lines = await (from ol in db.Set<OrderLine>()
                               join o in db.Set<OrderRecord>() on ol.OrderId equals o.Id
                               join p in db.Set<Product>() on ol.ProductId equals p.Id
                               where o.Kind == "Purchase" && o.Status != "Rejected" && o.CreatedAt >= since
                               select new { o.Id, o.Number, o.CreatedAt, ol.ProductId, p.Code, ol.UnitPrice }).ToListAsync(ct);
            foreach (var line in lines)
            {
                var others = lines.Where(x => x.ProductId == line.ProductId && x.Id != line.Id).Select(x => x.UnitPrice).Order().ToArray();
                if (others.Length < 2) continue;
                var median = others.Length % 2 == 1 ? others[others.Length / 2] : (others[others.Length / 2 - 1] + others[others.Length / 2]) / 2;
                if (median <= 0) continue;
                var deviation = (line.UnitPrice - median) / median;
                if (Math.Abs(deviation) < _opt.PriceDeviation) continue;
                result.Add(new("UnusualPrice", Math.Abs(deviation) >= 2 * _opt.PriceDeviation ? "High" : "Medium",
                    $"Unusual purchase price on {line.Number}",
                    $"{line.Code} at {line.UnitPrice:0.##} vs median {median:0.##} of {others.Length} other purchase lines ({deviation:+0%;-0%}).",
                    "PurchaseOrder", line.Id, $"|price - median| / median >= {_opt.PriceDeviation:0%} over the last {_opt.PriceLookbackDays} days", line.CreatedAt));
            }
        }

        if (Has(InvoiceReaders))
        {
            var invoices = await (from i in db.Set<Invoice>()
                                  join p in db.Set<Partner>() on i.PartnerId equals p.Id
                                  orderby i.CreatedAt
                                  select new { i.Id, i.Number, i.Kind, i.PartnerId, PartnerCode = p.Code, i.Total, i.CreatedAt }).ToListAsync(ct);
            var window = TimeSpan.FromDays(_opt.DuplicateInvoiceDays);
            for (var i = 0; i < invoices.Count; i++)
                for (var j = 0; j < i; j++)
                {
                    var (a, b) = (invoices[j], invoices[i]);
                    if (a.PartnerId != b.PartnerId || a.Kind != b.Kind || a.Total != b.Total || b.CreatedAt - a.CreatedAt > window) continue;
                    result.Add(new("PossibleDuplicateInvoice", "Medium", $"Possible duplicate invoice {b.Number}",
                        $"{b.Number} and {a.Number}: same {b.Kind.ToLowerInvariant()} partner {b.PartnerCode} and total {b.Total:0.##} within {_opt.DuplicateInvoiceDays} days.",
                        "Invoice", b.Id, $"same partner, kind and total within {_opt.DuplicateInvoiceDays} days", b.CreatedAt));
                    break;
                }
        }

        if (Has(ProductionReaders))
        {
            var batches = await db.Set<ProductionOrder>().Where(x => x.Status == "Completed").Select(x => new
            {
                x.Id, x.Number, x.Planned, x.Accepted, x.Rejected, x.CreatedAt,
                Consumption = db.Set<ProductionConsumption>().Where(c => c.ProductionOrderId == x.Id)
                    .Join(db.Set<Product>(), c => c.ProductId, p => p.Id, (c, p) => new { p.Code, c.PlannedQuantity, c.ActualQuantity }).ToList(),
            }).ToListAsync(ct);
            foreach (var batch in batches)
            {
                var findings = new List<string>();
                var produced = batch.Accepted + batch.Rejected;
                if (produced > 0 && batch.Rejected / produced >= _opt.ScrapTolerance)
                    findings.Add($"rejected {batch.Rejected:0.##} of {produced:0.##} ({batch.Rejected / produced:0.#%})");
                foreach (var c in batch.Consumption.Where(c => c.PlannedQuantity > 0 && (c.ActualQuantity - c.PlannedQuantity) / c.PlannedQuantity >= _opt.ScrapTolerance))
                    findings.Add($"{c.Code} used {c.ActualQuantity:0.##} vs planned {c.PlannedQuantity:0.##} ({(c.ActualQuantity - c.PlannedQuantity) / c.PlannedQuantity:+0.#%})");
                if (findings.Count == 0) continue;
                result.Add(new("UnexpectedScrap", findings.Count > 1 ? "High" : "Medium", $"Unexpected scrap on {batch.Number}", string.Join("; ", findings) + ".",
                    "ProductionOrder", batch.Id, $"rejected share or material overuse >= {_opt.ScrapTolerance:0%}", batch.CreatedAt));
            }
        }

        return [.. result.Where(x => sourceId is null || x.SourceId == sourceId)
            .OrderBy(x => x.Severity == "High" ? 0 : 1).ThenByDescending(x => x.OccurredAtUtc)];
    }

    public async Task<AuditEventDto[]> AuditAsync(AuditQuery query, CancellationToken ct)
    {
        Rules.Require(query.Days is >= 1 and <= 90, "invalid_period", "Choose between 1 and 90 days.");
        Rules.Require(query.Limit is >= 1 and <= 50, "invalid_limit", "Choose between 1 and 50 events.");
        var since = time.GetUtcNow().AddDays(-query.Days);
        var events = db.Set<AuditEvent>().Where(x => x.OccurredAt >= since);
        if (!string.IsNullOrWhiteSpace(query.Operation))
        {
            var pattern = "%" + query.Operation.Trim().Replace("%", "").Replace("_", "") + "%";
            events = events.Where(x => EF.Functions.ILike(x.Operation, pattern));
        }
        if (!string.IsNullOrWhiteSpace(query.Outcome)) events = events.Where(x => x.Outcome == query.Outcome.Trim());
        // Redacted metadata and request ids stay out; only who/what/when/outcome.
        return await (from e in events
                      join u in db.Set<AppUser>() on e.ActorId equals u.Id into users
                      from u in users.DefaultIfEmpty()
                      orderby e.OccurredAt descending
                      select new AuditEventDto(e.OccurredAt, u != null ? u.DisplayName : "system", e.Operation, e.TargetType, e.TargetId, e.Outcome))
            .Take(query.Limit).ToArrayAsync(ct);
    }
}
