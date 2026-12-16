using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Tests;

[Trait("Category", "PostgreSQL")]
public sealed class PostgresOperationsTests
{
    private static async Task<(OrderDto Order, FulfilmentResult Receipt, Guid Supplier)> ReceiveAsync(PostgresFixture f, string? lot, string currency = "TRY", decimal? rate = null)
    {
        var supplier = await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "TEST-SUP-" + Guid.NewGuid().ToString("N")[..6], "Synthetic supplier", "demo"));
        var order = await f.SendAsync<OrderInput, OrderDto>("Purchasing Officer", "/api/v1/orders",
            new(null, null, "TEST-PO-" + Guid.NewGuid().ToString("N")[..6], "Purchase", supplier.Id, [new(f.Raw, 10, 10, .2m)], Currency: currency, ExchangeRate: rate));
        order = await f.SendAsync<VersionInput, OrderDto>("Purchasing Officer", $"/api/v1/purchase-orders/{order.Id}/submit", new(order.Version));
        order = await f.SendAsync<DecisionInput, OrderDto>("Manager", $"/api/v1/purchase-orders/{order.Id}/decision", new(order.Version, true, "Synthetic approval"));
        using var purchaser = f.Client("Purchasing Officer");
        var detail = (await purchaser.GetFromJsonAsync<OrderDetail>($"/api/v1/orders/{order.Id}"))!;
        var receipt = await f.SendAsync<FulfilmentInput, FulfilmentResult>("Warehouse Officer", $"/api/v1/purchase-orders/{order.Id}/receipts", new(order.Version, f.A, [new(detail.Lines[0].Id, 10, lot)]));
        return (order, receipt, supplier.Id);
    }

    [PostgresFact]
    public async Task Master_data_keeps_discount_bin_and_purchase_unit()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var product = await f.SendAsync<ProductInput, EntityResult>("Warehouse Officer", "/api/v1/products",
            new(null, null, "TEST-BOX", "Synthetic boxed item", "unit", 0, SalePrice: 5, BinLocation: "A-01-3", PurchaseUnit: "box", PurchaseFactor: 12));
        var row = await f.Admin.Set<Product>().AsNoTracking().SingleAsync(x => x.Id == product.Id);
        Assert.Equal(("A-01-3", "box", 12m), (row.BinLocation, row.PurchaseUnit, row.PurchaseFactor));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("Warehouse Officer", "/api/v1/products", new ProductInput(null, null, "TEST-BAD", "Synthetic", "unit", 0, PurchaseFactor: 6)));

        var customer = await f.SendAsync<PartnerInput, EntityResult>("Sales Officer", "/api/v1/partners", new(null, null, "Customer", "TEST-DISC", "Synthetic customer", "demo", DiscountRate: .1m));
        Assert.Equal(.1m, (await f.Admin.Set<Partner>().AsNoTracking().SingleAsync(x => x.Id == customer.Id)).DiscountRate);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("Sales Officer", "/api/v1/partners", new PartnerInput(null, null, "Customer", "TEST-DISC2", "Synthetic", "demo", DiscountRate: .8m)));
    }

    [PostgresFact]
    public async Task Foreign_currency_order_keeps_rate_and_lots_are_traceable()
    {
        await using var f = await PostgresFixture.CreateAsync();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("Purchasing Officer", "/api/v1/orders",
            new OrderInput(null, null, "TEST-FX-BAD", "Purchase", Guid.NewGuid(), [new(f.Raw, 1, 1, 0)], Currency: "JPY", ExchangeRate: 1)));
        var (order, receipt, _) = await ReceiveAsync(f, "LOT-42", "EUR", 35.5m);
        Assert.Equal(("EUR", 35.5m), (order.Currency, order.ExchangeRate));

        var customer = await f.SendAsync<PartnerInput, EntityResult>("Sales Officer", "/api/v1/partners", new(null, null, "Customer", "TEST-LOT-C", "Synthetic customer", "demo"));
        var sale = await f.SendAsync<OrderInput, OrderDto>("Sales Officer", "/api/v1/orders", new(null, null, "TEST-SO-LOT", "Sales", customer.Id, [new(f.Raw, 4, 20, .2m)]));
        using var sales = f.Client("Sales Officer");
        var detail = (await sales.GetFromJsonAsync<OrderDetail>($"/api/v1/orders/{sale.Id}"))!;
        await f.SendAsync<FulfilmentInput, FulfilmentResult>("Warehouse Officer", $"/api/v1/sales-orders/{sale.Id}/deliveries", new(sale.Version, f.A, [new(detail.Lines[0].Id, 4, "LOT-42")]));

        using var warehouse = f.Client("Warehouse Officer");
        var trace = (await warehouse.GetFromJsonAsync<LotTrace[]>("/api/v1/lots/LOT-42"))!;
        Assert.Equal(["Receipt", "Delivery"], trace.Select(x => x.Kind));
        Assert.Equal([order.Id, sale.Id], trace.Select(x => x.OrderId));
        Assert.Empty((await warehouse.GetFromJsonAsync<LotTrace[]>("/api/v1/lots/UNKNOWN"))!);
        Assert.NotEqual(Guid.Empty, receipt.Id);
    }

    [PostgresFact]
    public async Task Manual_journal_keeps_cost_center_and_budget_is_upserted()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var accounts = await f.Admin.Set<Account>().AsNoTracking().Where(x => x.Active).OrderBy(x => x.Code).Select(x => x.Id).Take(2).ToArrayAsync();
        var journal = await f.SendAsync<JournalInput, EntityResult>("Accountant", "/api/v1/journals",
            new("TEST-CC", [new(accounts[0], 100, 0, "Production"), new(accounts[1], 0, 100)], "Synthetic cost center posting"));
        using var accountant = f.Client("Accountant");
        var detail = (await accountant.GetFromJsonAsync<JournalDetail>($"/api/v1/journals/{journal.Id}"))!;
        Assert.Contains(detail.Lines, x => x.CostCenter == "Production" && x.Debit == 100);

        var first = await f.SendAsync<BudgetInput, BudgetDto>("Accountant", "/api/v1/budgets", new(accounts[0], "2026-03", 500));
        var second = await f.SendAsync<BudgetInput, BudgetDto>("Accountant", "/api/v1/budgets", new(accounts[0], "2026-03", 750));
        Assert.Equal(first.Id, second.Id); Assert.Equal(750, second.Amount);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("Accountant", "/api/v1/budgets", new BudgetInput(accounts[0], "2026-13", 1)));
        Assert.Single((await accountant.GetFromJsonAsync<BudgetDto[]>("/api/v1/budgets?year=2026"))!);
        Assert.Equal(HttpStatusCode.Forbidden, await f.StatusAsync("Sales Officer", "/api/v1/budgets", new BudgetInput(accounts[0], "2026-04", 1)));
    }

    [PostgresFact]
    public async Task Work_centers_plan_capacity_and_receipts_are_inspected_once()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var center = await f.SendAsync<WorkCenterInput, WorkCenterDto>("Production Planner", "/api/v1/work-centers", new(null, null, "WC-1", "Synthetic line", 8));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("Production Planner", "/api/v1/work-centers", new WorkCenterInput(null, null, "WC-2", "Bad", 30)));
        var updated = await f.SendAsync<WorkCenterInput, WorkCenterDto>("Production Planner", "/api/v1/work-centers", new(center.Id, center.Version, "WC-1", "Synthetic line", 16));
        Assert.Equal(16, updated.HoursPerDay);

        var (_, receipt, _) = await ReceiveAsync(f, null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("Warehouse Officer", "/api/v1/quality-inspections", new InspectionInput(null, receipt.Id, "Failed", null)));
        Assert.Equal(HttpStatusCode.Forbidden, await f.StatusAsync("Production Planner", "/api/v1/quality-inspections", new InspectionInput(null, receipt.Id, "Passed", null)));
        var inspection = await f.SendAsync<InspectionInput, InspectionDto>("Warehouse Officer", "/api/v1/quality-inspections", new(null, receipt.Id, "Failed", "Two boxes damaged"));
        Assert.Equal("Failed", inspection.Result);
        await using var connection = await f.RuntimeAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"UPDATE erp.quality_inspections SET result = 'Passed' WHERE id = '{inspection.Id}'";
        await Assert.ThrowsAnyAsync<Exception>(() => command.ExecuteNonQueryAsync());
    }

    [PostgresFact]
    public async Task Purchase_requests_become_one_draft_order()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var supplier = await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "TEST-SUP-REQ", "Synthetic supplier", "demo"));
        var a = await f.SendAsync<PurchaseRequestInput, PurchaseRequestDto>("Production Planner", "/api/v1/purchase-requests", new(f.Raw, 5, "Line 1 running low"));
        var b = await f.SendAsync<PurchaseRequestInput, PurchaseRequestDto>("Warehouse Officer", "/api/v1/purchase-requests", new(f.Raw, 3, "Safety stock"));
        var c = await f.SendAsync<PurchaseRequestInput, PurchaseRequestDto>("Production Planner", "/api/v1/purchase-requests", new(f.Finished, 1, "Sample"));
        Assert.Equal(HttpStatusCode.Forbidden, await f.StatusAsync("Production Planner", "/api/v1/purchase-requests/order",
            new ConvertRequestsInput("TEST-PO-REQ", supplier.Id, [new(a.Id, a.Version, 10, .2m)])));

        // The planner only sees their own requests; purchasing sees all.
        using var planner = f.Client("Production Planner");
        Assert.Equal(2, (await planner.GetFromJsonAsync<PurchaseRequestDto[]>("/api/v1/purchase-requests"))!.Length);

        var order = await f.SendAsync<ConvertRequestsInput, OrderDto>("Purchasing Officer", "/api/v1/purchase-requests/order",
            new("TEST-PO-REQ", supplier.Id, [new(a.Id, a.Version, 10, .2m), new(b.Id, b.Version, 10, .2m)]));
        Assert.Equal(("Draft", 80m), (order.Status, order.Net));
        using var purchaser = f.Client("Purchasing Officer");
        var detail = (await purchaser.GetFromJsonAsync<OrderDetail>($"/api/v1/orders/{order.Id}"))!;
        Assert.Equal(8, Assert.Single(detail.Lines).Quantity);
        var all = (await purchaser.GetFromJsonAsync<PurchaseRequestDto[]>("/api/v1/purchase-requests"))!;
        Assert.All(all.Where(x => x.Id != c.Id), x => Assert.Equal(("Ordered", order.Id), (x.Status, x.OrderId!.Value)));
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Purchasing Officer", $"/api/v1/purchase-requests/{a.Id}/reject", new DecisionInput(a.Version + 1, false, "Late")));
        var rejected = await f.SendAsync<DecisionInput, PurchaseRequestDto>("Purchasing Officer", $"/api/v1/purchase-requests/{c.Id}/reject", new(c.Version, false, "Not needed"));
        Assert.Equal("Rejected", rejected.Status);
    }

    [PostgresFact]
    public async Task Attachments_follow_the_record_permissions()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var employee = await f.SendAsync<EmployeeInput, EntityResult>("HR Officer", "/api/v1/employees", new(null, null, "TEST-EMP-DOC", null, "Synthetic employee", 1000, 14));
        var content = Convert.ToBase64String(Encoding.UTF8.GetBytes("Synthetic contract"));
        Assert.Equal(HttpStatusCode.Forbidden, await f.StatusAsync("Accountant", "/api/v1/attachments", new AttachmentInput("Employee", employee.Id, "contract.txt", content)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("HR Officer", "/api/v1/attachments", new AttachmentInput("Employee", employee.Id, "run.exe", content)));
        var file = await f.SendAsync<AttachmentInput, AttachmentDto>("HR Officer", "/api/v1/attachments", new("Employee", employee.Id, "contract.txt", content));
        using var hr = f.Client("HR Officer");
        Assert.Single((await hr.GetFromJsonAsync<AttachmentDto[]>($"/api/v1/attachments?targetType=Employee&targetId={employee.Id}"))!);
        Assert.Equal("Synthetic contract", await hr.GetStringAsync($"/api/v1/attachments/{file.Id}/file"));
        Assert.True(await f.Admin.Set<AuditEvent>().AnyAsync(x => x.Operation == "DownloadEmployeeFile"));
        using var accountant = f.Client("Accountant");
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.GetAsync($"/api/v1/attachments/{file.Id}/file")).StatusCode);

        await f.SendAsync<VersionInput, AttachmentDto>("HR Officer", $"/api/v1/attachments/{file.Id}/remove", new(1));
        Assert.Empty((await hr.GetFromJsonAsync<AttachmentDto[]>($"/api/v1/attachments?targetType=Employee&targetId={employee.Id}"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await hr.GetAsync($"/api/v1/attachments/{file.Id}/file")).StatusCode);
    }

    [PostgresFact]
    public async Task Privileged_roles_need_a_two_step_session_when_enforced()
    {
        await using var f = await PostgresFixture.CreateAsync(new() { ["Erp:RequireMfaForPrivilegedRoles"] = "true" });
        using var plain = f.Client("Accountant");
        Assert.Equal(HttpStatusCode.OK, (await plain.GetAsync("/api/v1/me")).StatusCode);
        var denied = await plain.GetAsync("/api/v1/invoices");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Contains("mfa_required", await denied.Content.ReadAsStringAsync());
        using var verified = f.Client("Accountant", "aal2");
        Assert.Equal(HttpStatusCode.OK, (await verified.GetAsync("/api/v1/invoices")).StatusCode);
        using var sales = f.Client("Sales Officer");
        Assert.Equal(HttpStatusCode.OK, (await sales.GetAsync("/api/v1/orders")).StatusCode);
    }
}
