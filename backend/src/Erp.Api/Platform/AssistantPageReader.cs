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
            "finance-reports" => RecordId is null && Tab is "receivables" or "payables" or "cash" or "vat" or "statements" or "budget" or "costcenters",
            "account/security" or "admin/permissions" or "purchase-requests" or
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
            "account/security" or "dashboard" => [],
            "admin/permissions" => [Capabilities.Users],
            "finance-reports" => [Capabilities.FinanceRead],
            "purchase-requests" => [Capabilities.StockRead, Capabilities.Production, Capabilities.OwnLeave, Capabilities.Purchase, Capabilities.PurchaseDraft],
            _ => throw new InvalidOperationException(),
        };
        var actor = await access.RequireAsync(ct, caps);
        var id = page.RecordId;
        object data = page.Page switch
        {
            "account/security" => new { currentSessionHasMfa = access.SessionHasMfa, privilegedActionsRequireMfa = access.RequiresMfa(actor),
                scope = "Current session only. Enrollment status is not available. Never ask for codes or secrets." },
            "admin/permissions" => await (from grant in db.Set<RolePermission>()
                join role in db.Set<Role>() on grant.RoleId equals role.Id
                join permission in db.Set<Permission>() on grant.PermissionId equals permission.Id
                orderby role.Name, permission.Code select new { role = role.Name, permission = permission.Code }).ToArrayAsync(ct),
            "purchase-requests" => await RequestsAsync(actor, ct),
            "finance-reports" => await FinanceReportAsync(page.Tab!, ct),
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

    private async Task<object> RequestsAsync(ActorDto actor, CancellationToken ct)
    {
        var all = PurchaseRequestService.CanBuy(actor);
        var visible = db.Set<PurchaseRequest>().Where(x => all || x.CreatedBy == actor.Id);
        return new
        {
            scope = all ? "All requests" : "Own requests only",
            byStatus = await visible.GroupBy(x => x.Status).Select(g => new { status = g.Key, count = g.Count() }).ToArrayAsync(ct),
            recent = await (from request in visible join product in db.Set<Product>() on request.ProductId equals product.Id
                orderby request.CreatedAt descending, request.Id
                select new { request.Number, product = product.Code, request.Quantity, request.Status }).Take(10).ToArrayAsync(ct)
        };
    }

    private async Task<object> FinanceReportAsync(string tab, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (tab == "cash") return (await tools.GetCashFlowForecastAsync(ct)).Data;
        if (tab is "receivables" or "payables")
        {
            var kind = tab == "receivables" ? "Sale" : "Purchase";
            var balances = await db.Set<Invoice>().Where(i => i.Kind == kind).Select(i => new
            {
                i.DueDate, i.CreatedAt,
                open = i.Total - db.Set<Allocation>().Where(a => a.InvoiceId == i.Id).Sum(a => a.Amount)
                    - db.Set<CreditNote>().Where(c => c.InvoiceId == i.Id).Sum(c => c.Total)
            }).ToArrayAsync(ct);
            var open = balances.Where(i => i.open > 0).ToArray();
            return new { today, kind, total = open.Sum(i => i.open),
                ageing = open.GroupBy(i => (today.DayNumber - (i.DueDate ?? DateOnly.FromDateTime(i.CreatedAt.UtcDateTime).AddDays(30)).DayNumber) switch
                {
                    <= 0 => "Not due", <= 30 => "1–30", <= 60 => "31–60", <= 90 => "61–90", _ => "90+"
                }).Select(g => new { daysLate = g.Key, amount = g.Sum(i => i.open), count = g.Count() }).ToArray() };
        }
        if (tab == "vat")
        {
            var taxes = from l in db.Set<InvoiceLine>() join i in db.Set<Invoice>() on l.InvoiceId equals i.Id
                        select new { i.Kind, l.Tax };
            var output = await taxes.Where(x => x.Kind == "Sale").SumAsync(x => x.Tax, ct)
                - await db.Set<CreditNote>().SumAsync(x => x.Tax, ct);
            var input = await taxes.Where(x => x.Kind == "Purchase").SumAsync(x => x.Tax, ct);
            return new { scope = "All periods, after credit notes", output, input, net = output - input };
        }

        var lines = from l in db.Set<JournalLine>() join j in db.Set<Journal>() on l.JournalId equals j.Id
                    join a in db.Set<Account>() on l.AccountId equals a.Id
                    select new { l.AccountId, l.CostCenter, l.Debit, l.Credit, j.PostedAt, a.Kind, a.Code };
        if (tab == "costcenters")
            return new { scope = "All periods, assigned lines only", centers = await reports.PageAsync(
                lines.Where(x => x.CostCenter != null && x.CostCenter != "").GroupBy(x => x.CostCenter)
                    .Select(g => new { center = g.Key, netDebit = g.Sum(x => x.Debit - x.Credit) })
                    .OrderByDescending(x => x.netDebit).ThenBy(x => x.center), 1, 20, ct) };
        if (tab == "budget")
        {
            var start = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
            var end = start.AddMonths(1);
            var period = start.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
            var monthly = lines.Where(x => x.PostedAt >= start && x.PostedAt < end);
            var accounts = db.Set<Account>().Select(a => new
            {
                a.Code, a.Kind,
                budget = db.Set<Budget>().Where(b => b.AccountId == a.Id && b.Period == period).Select(b => (decimal?)b.Amount).FirstOrDefault(),
                actual = monthly.Where(x => x.AccountId == a.Id).Sum(x => x.Kind == "Revenue" ? x.Credit - x.Debit : x.Debit - x.Credit)
            });
            return new { period, scope = "Current UTC month, independent of local filters",
                rows = await reports.PageAsync(accounts.Where(a => a.budget != null || ((a.Kind == "Expense" || a.Kind == "Revenue") && a.actual != 0))
                    .OrderBy(a => a.Code), 1, 20, ct) };
        }
        return new { scope = "All posted periods", balances = await lines.GroupBy(x => x.Kind)
            .Select(g => new { kind = g.Key, debit = g.Sum(x => x.Debit), credit = g.Sum(x => x.Credit) }).ToArrayAsync(ct) };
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
            outstanding = x.Total - db.Set<Allocation>().Where(a => a.InvoiceId == x.Id).Sum(a => a.Amount)
                - db.Set<CreditNote>().Where(n => n.InvoiceId == x.Id).Sum(n => n.Total) });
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
