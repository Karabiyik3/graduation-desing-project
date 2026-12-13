using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Identity;
using Erp.Api.Modules;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Platform;

// Only navigation identifiers cross the client boundary. All figures come from the ERP.
public sealed record AssistantPageContext(string Page, string? Tab = null, Guid? RecordId = null)
{
    public void Validate()
    {
        var valid = Page switch
        {
            "dashboard" or "my-leave" or "partners" or "payments" or "admin/users" => Tab is null && RecordId is null,
            "sales" or "purchasing" or "recruitment" => Tab is null,
            "production" when RecordId is null => Tab is "orders" or "boms" or "report",
            "invoices" when RecordId is null => Tab is "sales" or "purchase",
            "production" or "invoices" => Tab is null,
            "inventory" => RecordId is null && Tab is "balances" or "movements",
            "catalog" => RecordId is null && Tab is "products" or "warehouses",
            "accounting" => RecordId is null && Tab is "journal" or "trial",
            "hr" => RecordId is null && Tab is "employees" or "leave" or "time" or "payroll",
            "sustainability" => RecordId is null && Tab is "indicators" or "observations" or "allocations" or "transport",
            "admin/audit" => RecordId is null && Tab is "audit" or "messages",
            _ => false,
        };
        Rules.Require(valid && RecordId != Guid.Empty, "invalid_page_context", "Unknown ERP page, tab or record.");
    }
}

public sealed class AssistantPageReader(ErpDbContext db, ActorAccess access, ReportService reports, IErpTools tools, TimeProvider time)
{
    public async Task<ToolResult<object>> ReadAsync(AssistantPageContext page, CancellationToken ct)
    {
        page.Validate();
        var caps = page.Page switch
        {
            "my-leave" => new[] { Capabilities.OwnLeave },
            "sales" => [Capabilities.Sales, Capabilities.CommercialSummary, Capabilities.Deliver],
            "purchasing" => [Capabilities.Purchase, Capabilities.CommercialSummary, Capabilities.Receive],
            "partners" => [Capabilities.Sales, Capabilities.Purchase, Capabilities.PurchaseDraft],
            "catalog" => [Capabilities.Master, Capabilities.StockRead],
            "inventory" => [Capabilities.StockRead],
            "invoices" or "payments" or "accounting" => [Capabilities.FinanceRead],
            "production" => [Capabilities.Production, Capabilities.ProductionRead],
            "sustainability" => [Capabilities.EnergyRead, Capabilities.EnergyWarehouse, Capabilities.EnergyBatch],
            "hr" => [Capabilities.Hr],
            "recruitment" => [Capabilities.Recruit],
            "admin/users" => [Capabilities.Users],
            "admin/audit" => [Capabilities.Audit],
            "dashboard" => [],
            _ => throw new InvalidOperationException(),
        };
        var actor = await access.RequireAsync(ct, caps);
        var id = page.RecordId;
        object data = page.Page switch
        {
            "dashboard" => await reports.DashboardAsync(actor, ct),
            "my-leave" => (await tools.GetOwnLeaveContextAsync(time.GetUtcNow().Year, ct)).Data,
            "sales" or "purchasing" => await OrdersAsync(page, actor, ct),
            "partners" => await reports.PageAsync(db.Set<Partner>()
                .Where(p => p.Kind == "Customer" ? actor.Permissions.Contains(Capabilities.Sales)
                    : actor.Permissions.Contains(Capabilities.Purchase) || actor.Permissions.Contains(Capabilities.PurchaseDraft))
                .OrderBy(x => x.Code).Select(x => new { x.Code, x.Name, x.Kind, x.Active }), 1, 10, ct),
            "catalog" when page.Tab == "warehouses" => await reports.PageAsync(db.Set<Warehouse>().OrderBy(x => x.Code).Select(x => new { x.Code, x.Name, x.Active }), 1, 10, ct),
            "catalog" => await reports.PageAsync(db.Set<Product>().OrderBy(x => x.Code).Select(x => new { x.Code, x.Name, x.Unit, x.ReorderLevel }), 1, 10, ct),
            "inventory" when page.Tab == "movements" => await reports.PageAsync(from l in db.Set<StockLine>()
                join p in db.Set<Product>() on l.ProductId equals p.Id join w in db.Set<Warehouse>() on l.WarehouseId equals w.Id
                orderby l.CreatedAt descending, l.Id select new { product = p.Code, warehouse = w.Code, l.SignedQuantity, l.CreatedAt }, 1, 10, ct),
            "inventory" => await reports.PageAsync(from b in db.Set<StockBalance>()
                join p in db.Set<Product>() on b.ProductId equals p.Id join w in db.Set<Warehouse>() on b.WarehouseId equals w.Id
                orderby b.Quantity >= p.ReorderLevel, p.Code, w.Code
                select new { product = p.Code, warehouse = w.Code, b.Quantity, p.ReorderLevel, belowReorder = b.Quantity < p.ReorderLevel }, 1, 15, ct),
            "invoices" => await InvoicesAsync(page, ct),
            "payments" => new { payments = await db.Set<Payment>().CountAsync(ct), amount = await db.Set<Payment>().SumAsync(x => x.Amount, ct), allocated = await db.Set<Allocation>().SumAsync(x => x.Amount, ct) },
            "accounting" when page.Tab == "trial" => await reports.PageAsync(from line in db.Set<JournalLine>()
                join account in db.Set<Account>() on line.AccountId equals account.Id group line by account.Code into g orderby g.Key
                select new { account = g.Key, debit = g.Sum(x => x.Debit), credit = g.Sum(x => x.Credit) }, 1, 20, ct),
            "accounting" => await reports.JournalsAsync(null, 1, 10, ct),
            "production" when id.HasValue => Rules.Found(await db.Set<ProductionOrder>().Where(x => x.Id == id).Select(x => new { x.Number, x.Status, x.Planned, x.Accepted, x.Rejected, x.TotalCost }).SingleOrDefaultAsync(ct)),
            "production" when page.Tab == "boms" => new { recipes = await db.Set<Recipe>().CountAsync(ct), active = await db.Set<Recipe>().CountAsync(x => x.Active, ct) },
            "production" => await reports.PageAsync(db.Set<ProductionOrder>().OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Select(x => new { x.Number, x.Planned, x.Accepted, x.Rejected, x.Status }), 1, 10, ct),
            "hr" => await HrAsync(page.Tab, ct),
            "recruitment" when id.HasValue => Rules.Found(await db.Set<JobPosting>().Where(x => x.Id == id).Select(x => new { x.Title, x.Status, applications = db.Set<JobApplication>().Count(a => a.PostingId == x.Id) }).SingleOrDefaultAsync(ct)),
            "recruitment" => await reports.PageAsync(db.Set<JobPosting>().OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Select(x => new { x.Title, x.Status, applications = db.Set<JobApplication>().Count(a => a.PostingId == x.Id) }), 1, 10, ct),
            "sustainability" => await EnergyAsync(page.Tab, actor, ct),
            "admin/users" => new { active = await db.Set<AppUser>().CountAsync(x => x.Active, ct), inactive = await db.Set<AppUser>().CountAsync(x => !x.Active, ct) },
            "admin/audit" when page.Tab == "messages" => await db.Set<OutboxMessage>().GroupBy(x => x.Status).Select(g => new { status = g.Key, count = g.Count() }).ToArrayAsync(ct),
            "admin/audit" => (await tools.GetAuditEventsAsync(new AuditQuery(null, null, 7, 10), ct)).Data,
            _ => throw new InvalidOperationException(),
        };
        var view = string.Join("/", new[] { page.Page, page.Tab, id?.ToString() }.Where(x => x != null));
        return new(data, time.GetUtcNow(), $"Current ERP view: {view}. Page samples include their total where available.", ["page:" + view]);
    }

    private async Task<object> OrdersAsync(AssistantPageContext page, ActorDto actor, CancellationToken ct)
    {
        var sales = page.Page == "sales";
        var query = db.Set<OrderRecord>().Where(x => x.Kind == (sales ? "Sales" : "Purchase"));
        var maySeeAmounts = actor.Permissions.Contains(sales ? Capabilities.Sales : Capabilities.Purchase) || actor.Permissions.Contains(Capabilities.CommercialSummary);
        var records = query.Select(x => new { x.Id, x.Number, x.Status, total = maySeeAmounts ? x.Net + x.Tax : (decimal?)null });
        if (page.RecordId is Guid id) return Rules.Found(await records.SingleOrDefaultAsync(x => x.Id == id, ct));
        return await reports.PageAsync(records.OrderBy(x => x.Number), 1, 10, ct);
    }

    private async Task<object> InvoicesAsync(AssistantPageContext page, CancellationToken ct)
    {
        var records = db.Set<Invoice>().Select(x => new { x.Id, x.Kind, x.Number, x.Total, x.Status, x.DueDate,
            outstanding = x.Total - db.Set<Allocation>().Where(a => a.InvoiceId == x.Id).Sum(a => a.Amount) });
        if (page.RecordId is Guid id) return Rules.Found(await records.SingleOrDefaultAsync(x => x.Id == id, ct));
        return await reports.PageAsync(records.Where(x => x.Kind == (page.Tab == "sales" ? "Sale" : "Purchase")).OrderBy(x => x.Number), 1, 10, ct);
    }

    private async Task<object> HrAsync(string? tab, CancellationToken ct) => tab switch
    {
        "leave" => await db.Set<LeaveRequest>().GroupBy(x => x.Status).Select(g => new { status = g.Key, count = g.Count() }).ToArrayAsync(ct),
        "time" => await db.Set<TimeEntry>().GroupBy(x => x.Kind).Select(g => new { kind = g.Key, hours = g.Sum(x => x.Hours) }).ToArrayAsync(ct),
        "payroll" => await reports.PageAsync(db.Set<PayrollDraft>().GroupBy(x => x.Period).OrderByDescending(g => g.Key).Select(g => new { period = g.Key, drafts = g.Count() }), 1, 10, ct),
        _ => new { activeStaff = await db.Set<Employee>().CountAsync(x => x.Active, ct), pendingLeave = await db.Set<LeaveRequest>().CountAsync(x => x.Status == "Pending", ct) },
    };

    private async Task<object> EnergyAsync(string? tab, ActorDto actor, CancellationToken ct)
    {
        var records = await db.Set<EnergyObservation>().Where(x => !db.Set<EnergyObservation>().Any(y => y.SupersedesId == x.Id))
            .Select(x => new { x.Id, x.Carrier, x.Quantity, x.Unit, x.EvidenceStatus, x.SourceMetadata }).ToArrayAsync(ct);
        var visible = records.Where(x => ErpEndpoints.CanReadEnergySource(x.SourceMetadata, actor.Permissions)).ToArray();
        if (tab == "allocations")
        {
            var ids = visible.Select(x => x.Id).ToArray();
            return await (from a in db.Set<EnergyAllocation>() join o in db.Set<EnergyObservation>() on a.ObservationId equals o.Id
                where ids.Contains(o.Id) group a by new { o.Carrier, o.Unit } into g
                select new { g.Key.Carrier, g.Key.Unit, allocations = g.Count(), quantity = g.Sum(x => x.Quantity) }).ToArrayAsync(ct);
        }
        return visible
            .Where(x => tab != "transport" || x.Carrier == "Fuel")
            .GroupBy(x => new { x.Carrier, x.Unit, x.EvidenceStatus }).Select(g => new { g.Key.Carrier, g.Key.Unit, g.Key.EvidenceStatus, observations = g.Count(), quantity = g.Any(x => x.Quantity.HasValue) ? g.Sum(x => x.Quantity) : null }).ToArray();
    }
}
