using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Tests;

[Trait("Category", "PostgreSQL")]
public sealed class PostgresWorkflowTests
{
    [PostgresFact]
    public async Task Purchase_receipt_invoice_and_payment_commit_balanced_source_links()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var supplier = await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "TEST-SUP", "Synthetic supplier", "demo"));
        var order = await f.SendAsync<OrderInput, OrderDto>("Purchasing Officer", "/api/v1/orders", new(null, null, "TEST-PO", "Purchase", supplier.Id, [new(f.Raw, 100, 10, .2m)]));
        order = await f.SendAsync<VersionInput, OrderDto>("Purchasing Officer", $"/api/v1/purchase-orders/{order.Id}/submit", new(order.Version));
        order = await f.SendAsync<DecisionInput, OrderDto>("Manager", $"/api/v1/purchase-orders/{order.Id}/decision", new(order.Version, true, "Synthetic approval"));
        using var purchaser = f.Client("Purchasing Officer");
        var detail = (await purchaser.GetFromJsonAsync<OrderDetail>($"/api/v1/orders/{order.Id}"))!;
        using var manager = f.Client("Manager");
        var purchases = await manager.GetFromJsonAsync<PageDto<OrderDto>>("/api/v1/orders?kind=Purchase");
        var sales = await manager.GetFromJsonAsync<PageDto<OrderDto>>("/api/v1/orders?kind=Sales");
        Assert.Equal(order.Id, Assert.Single(purchases!.Items).Id);
        Assert.Empty(sales!.Items);
        Assert.Equal(0, sales.TotalCount);
        var receipt = await f.SendAsync<FulfilmentInput, FulfilmentResult>("Warehouse Officer", $"/api/v1/purchase-orders/{order.Id}/receipts", new(order.Version, f.A, [new(detail.Lines[0].Id, 100)]));
        var invoice = await f.SendAsync<InvoiceInput, InvoiceResult>("Accountant", "/api/v1/invoices", new("TEST-PINV", "Purchase", supplier.Id, order.Id, receipt.Id, receipt.OrderVersion, [new(f.Raw, 100, 10, .2m)]));
        var payment = await f.SendAsync<PaymentInput, PaymentResult>("Accountant", "/api/v1/payments", new(supplier.Id, f.Cash, 1200, [new(invoice.Id, 1200)]));
        Assert.Equal(1200, invoice.Total); Assert.Equal(0, payment.Unallocated);
        var balance = await f.BalanceAsync(f.Raw); Assert.Equal(100, balance.Quantity); Assert.Equal(1000, balance.InventoryValue);
        Assert.True(await f.Admin.Set<Receipt>().AnyAsync(x => x.Id == receipt.Id && x.MovementId == receipt.MovementId && x.JournalId == receipt.JournalId));
        await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task Sales_order_does_not_consume_stock_until_delivery_and_payment_cannot_exceed_invoice()
    {
        await using var f = await PostgresFixture.CreateAsync(); await f.OpenStockAsync(f.Raw, 10, 10);
        var customer = await f.SendAsync<PartnerInput, EntityResult>("Sales Officer", "/api/v1/partners", new(null, null, "Customer", "TEST-CUST", "Synthetic customer", "demo"));
        var order = await f.SendAsync<OrderInput, OrderDto>("Sales Officer", "/api/v1/orders", new(null, null, "TEST-SO", "Sales", customer.Id, [new(f.Raw, 3, 20, .2m)]));
        Assert.Equal(10, (await f.BalanceAsync(f.Raw)).Quantity);
        using var sales = f.Client("Sales Officer"); var detail = (await sales.GetFromJsonAsync<OrderDetail>($"/api/v1/orders/{order.Id}"))!;
        var delivery = await f.SendAsync<FulfilmentInput, FulfilmentResult>("Warehouse Officer", $"/api/v1/sales-orders/{order.Id}/deliveries", new(order.Version, f.A, [new(detail.Lines[0].Id, 3)]));
        Assert.Equal(7, (await f.BalanceAsync(f.Raw)).Quantity); Assert.Equal(70, (await f.BalanceAsync(f.Raw)).InventoryValue);
        var invoice = await f.SendAsync<InvoiceInput, InvoiceResult>("Accountant", "/api/v1/invoices", new("TEST-SINV", "Sale", customer.Id, order.Id, null, delivery.OrderVersion, [new(f.Raw, 3, 20, .2m)]));
        Assert.Equal(72, invoice.Total);
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Accountant", "/api/v1/payments", new PaymentInput(customer.Id, f.Cash, 73, [new(invoice.Id, 73)])));
        await f.SendAsync<PaymentInput, PaymentResult>("Accountant", "/api/v1/payments", new(customer.Id, f.Cash, 72, [new(invoice.Id, 72)]));
        await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task Duplicate_command_replays_once_and_changed_payload_is_rejected()
    {
        await using var f = await PostgresFixture.CreateAsync(); var requestId = Guid.NewGuid();
        var input = new MovementInput("In", f.A, null, [new(f.Raw, 10, 10)], "Synthetic opening");
        var first = await f.SendAsync<MovementInput, MovementResult>("Warehouse Officer", "/api/v1/stock-movements", input, requestId);
        var replay = await f.SendAsync<MovementInput, MovementResult>("Warehouse Officer", "/api/v1/stock-movements", input, requestId);
        Assert.Equal(first, replay); Assert.Equal(10, (await f.BalanceAsync(f.Raw)).Quantity);
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Warehouse Officer", "/api/v1/stock-movements", input with { Reason = "Changed input" }, requestId));
        await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task Transfer_and_linked_reversal_preserve_total_stock_and_value()
    {
        await using var f = await PostgresFixture.CreateAsync(); await f.OpenStockAsync(f.Raw, 10, 10);
        var transfer = await f.SendAsync<MovementInput, MovementResult>("Warehouse Officer", "/api/v1/stock-movements", new("Transfer", f.A, f.B, [new(f.Raw, 3)], "Synthetic transfer"));
        Assert.Equal(7, (await f.BalanceAsync(f.Raw)).Quantity); Assert.Equal(3, (await f.BalanceAsync(f.Raw, f.B)).Quantity);
        await f.SendAsync<ReversalInput, MovementResult>("Warehouse Officer", $"/api/v1/stock-movements/{transfer.Id}/reversal", new("Synthetic correction"));
        Assert.Equal(10, (await f.BalanceAsync(f.Raw)).Quantity); Assert.Equal(0, (await f.BalanceAsync(f.Raw, f.B)).Quantity);
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Warehouse Officer", $"/api/v1/stock-movements/{transfer.Id}/reversal", new ReversalInput("Repeated correction")));
        await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task Concurrent_stock_issues_cannot_oversell()
    {
        await using var f = await PostgresFixture.CreateAsync(); await f.OpenStockAsync(f.Raw, 10, 10);
        var input = new MovementInput("Out", f.A, null, [new(f.Raw, 7)], "Synthetic concurrent issue");
        var results = await Task.WhenAll(f.StatusAsync("Warehouse Officer", "/api/v1/stock-movements", input), f.StatusAsync("Warehouse Officer", "/api/v1/stock-movements", input));
        Assert.Single(results, x => x == HttpStatusCode.OK); Assert.Single(results, x => x == HttpStatusCode.Conflict);
        Assert.Equal(3, (await f.BalanceAsync(f.Raw)).Quantity); await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task Finance_failure_rolls_back_delivery_stock_and_success_audit_together()
    {
        await using var f = await PostgresFixture.CreateAsync(); await f.OpenStockAsync(f.Raw, 10, 10);
        var customer = await f.SendAsync<PartnerInput, EntityResult>("Sales Officer", "/api/v1/partners", new(null, null, "Customer", "C", "Synthetic customer", "demo"));
        var order = await f.SendAsync<OrderInput, OrderDto>("Sales Officer", "/api/v1/orders", new(null, null, "SO", "Sales", customer.Id, [new(f.Raw, 3, 20, 0)]));
        var account = await f.Admin.Set<Account>().SingleAsync(x => x.Code == "COGS"); account.Active = false; await f.Admin.SaveChangesAsync();
        var line = await f.Admin.Set<OrderLine>().AsNoTracking().SingleAsync(x => x.OrderId == order.Id);
        var requestId = Guid.NewGuid();
        var status = await f.StatusAsync("Warehouse Officer", $"/api/v1/sales-orders/{order.Id}/deliveries", new FulfilmentInput(order.Version, f.A, [new(line.Id, 3)]), requestId);
        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal(10, (await f.BalanceAsync(f.Raw)).Quantity);
        Assert.False(await f.Admin.Set<Delivery>().AnyAsync());
        Assert.False(await f.Admin.Set<StockMovement>().AnyAsync(x => x.SourceType == "Delivery"));
        Assert.False(await f.Admin.Set<AuditEvent>().AnyAsync(x => x.RequestId == requestId && x.Outcome == "Succeeded"));
        Assert.True(await f.Admin.Set<AuditEvent>().AnyAsync(x => x.RequestId == requestId && x.Outcome == "Failed"));
        await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task Revoked_role_is_checked_before_replaying_an_earlier_success()
    {
        await using var f = await PostgresFixture.CreateAsync(); var requestId = Guid.NewGuid();
        var input = new MovementInput("In", f.A, null, [new(f.Raw, 10, 10)], "Synthetic initial command");
        await f.SendAsync<MovementInput, MovementResult>("Warehouse Officer", "/api/v1/stock-movements", input, requestId);
        var subject = f.Subject("Warehouse Officer");
        var user = await f.Admin.Set<AppUser>().AsNoTracking().SingleAsync(x => x.Id == subject);
        await f.SendAsync<RolesInput, EntityResult>("Administrator", $"/api/v1/users/{subject}/roles", new(user.Version, true, ["Employee"]), method: HttpMethod.Put);
        Assert.Equal(HttpStatusCode.Forbidden, await f.StatusAsync("Warehouse Officer", "/api/v1/stock-movements", input, requestId));
        Assert.Equal(10, (await f.BalanceAsync(f.Raw)).Quantity);
        using var manager = f.Client("Manager"); Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/v1/employees")).StatusCode);
    }

    [PostgresFact]
    public async Task Pending_leave_does_not_reduce_allowance_and_concurrent_decisions_recheck_usage()
    {
        await using var f = await PostgresFixture.CreateAsync(); var subject = f.Subject("Employee");
        var employee = await f.Admin.Set<Employee>().SingleAsync(x => x.UserId == subject); employee.LeaveAllowance = 5; await f.Admin.SaveChangesAsync();
        var first = await f.SendAsync<LeaveInput, LeaveDto>("Employee", "/api/v1/me/leave-requests", new(new(2026, 11, 16), new(2026, 11, 18), "Annual"));
        var second = await f.SendAsync<LeaveInput, LeaveDto>("Employee", "/api/v1/me/leave-requests", new(new(2026, 11, 23), new(2026, 11, 25), "Annual"));
        using var client = f.Client("Employee"); var context = await client.GetFromJsonAsync<LeaveContext>("/api/v1/me/leave-context?year=2026"); Assert.Equal(5, context!.Remaining);
        var statuses = await Task.WhenAll(f.StatusAsync("HR Officer", $"/api/v1/leave-requests/{first.Id}/decision", new DecisionInput(first.Version, true, "Demo approval")),
            f.StatusAsync("HR Officer", $"/api/v1/leave-requests/{second.Id}/decision", new DecisionInput(second.Version, true, "Demo approval")));
        Assert.Single(statuses, x => x == HttpStatusCode.OK); Assert.Single(statuses, x => x == HttpStatusCode.Conflict);
        context = await client.GetFromJsonAsync<LeaveContext>("/api/v1/me/leave-context?year=2026"); Assert.Equal(2, context!.Remaining);
        var reduce = new EmployeeInput(employee.Id, employee.Version, employee.Code, subject, employee.Name, employee.DemoBaseSalary, 2);
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("HR Officer", $"/api/v1/employees/{employee.Id}", reduce, method: HttpMethod.Put));
        var unlink = reduce with { LeaveAllowance = 5, UserId = null };
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("HR Officer", $"/api/v1/employees/{employee.Id}", unlink, method: HttpMethod.Put));
    }

    [PostgresFact]
    public async Task Production_cost_and_energy_examples_preserve_batch_and_existing_stock_scopes()
    {
        await using var f = await PostgresFixture.CreateAsync(); await f.OpenStockAsync(f.Raw, 300, 85); await f.OpenStockAsync(f.Finished, 20, 295);
        var recipe = await f.SendAsync<RecipeInput, EntityResult>("Production Planner", "/api/v1/recipes", new(f.Finished, "demo-v1", 30, 10, [new(f.Raw, 3)]));
        var plan = await f.SendAsync<PlanInput, PlanResult>("Production Planner", "/api/v1/production-orders", new("SC03", recipe.Id, f.A, 100));
        Assert.Equal(300, (await f.BalanceAsync(f.Raw)).Quantity);
        var completion = await f.SendAsync<CompletionInput, CompletionResult>("Production Planner", $"/api/v1/production-orders/{plan.Id}/completion", new(plan.Version, 98, 2, [new(f.Raw, 300)]));
        Assert.Equal(29500, completion.TotalCost); Assert.Equal(301.0204m, completion.CostPerAcceptedUnit);
        var balance = await f.BalanceAsync(f.Finished); Assert.Equal(118, balance.Quantity); Assert.Equal(35400, balance.InventoryValue); Assert.Equal(300, balance.InventoryValue / balance.Quantity);
        var start = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero); var end = start.AddDays(1);
        await f.SendAsync<ObservationInput, EntityResult>("Production Planner", "/api/v1/energy/observations", new("Electricity", "kWh", start, end, "Measured", 196, null, null, "SC13", "Synthetic meter evidence", null, null, null, [new(plan.Id, null, null, 196, "Batch meter")]));
        using var client = f.Client("Production Planner");
        var indicators = await client.GetFromJsonAsync<IndicatorDto[]>($"/api/v1/sustainability/indicators?from=2026-11-01T00:00:00Z&to=2026-11-03T00:00:00Z&productionOrderId={plan.Id}");
        Assert.Equal(196, Assert.Single(indicators!).Quantity); Assert.Equal(2, indicators![0].PerUnit); await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task Unknown_energy_stays_unavailable_and_replacement_excludes_the_old_source()
    {
        await using var f = await PostgresFixture.CreateAsync(); var start = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero); var end = start.AddDays(1);
        var unknown = await f.SendAsync<ObservationInput, EntityResult>("Warehouse Officer", "/api/v1/energy/observations", new("Electricity", "kWh", start, end, "Unknown", null, null, null, "UNKNOWN", "Missing synthetic reading", null, null, null, [new(null, f.A, null, 0, "Warehouse scope")]));
        using var client = f.Client("Warehouse Officer"); var url = $"/api/v1/sustainability/indicators?from=2026-11-01T00:00:00Z&to=2026-11-03T00:00:00Z&warehouseId={f.A}";
        var result = Assert.Single((await client.GetFromJsonAsync<IndicatorDto[]>(url))!); Assert.Null(result.Quantity); Assert.Equal(1, result.UnknownSources);
        await f.SendAsync<ObservationInput, EntityResult>("Warehouse Officer", "/api/v1/energy/observations", new("Electricity", "kWh", start, end, "Measured", null, 100, 296, "ACTUAL", "Synthetic meter replacement", unknown.Id, unknown.Version, null, [new(null, f.A, null, 196, "Warehouse scope")]));
        result = Assert.Single((await client.GetFromJsonAsync<IndicatorDto[]>(url))!); Assert.Equal(196, result.Quantity); Assert.Equal(0, result.UnknownSources);
        await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task One_transport_journey_is_distributed_without_counting_parent_and_children_twice()
    {
        await using var f = await PostgresFixture.CreateAsync(); await f.OpenStockAsync(f.Raw, 20, 10);
        var first = await f.SendAsync<MovementInput, MovementResult>("Warehouse Officer", "/api/v1/stock-movements", new("Transfer", f.A, f.B, [new(f.Raw, 3)], "Shipment one"));
        var second = await f.SendAsync<MovementInput, MovementResult>("Warehouse Officer", "/api/v1/stock-movements", new("Transfer", f.A, f.B, [new(f.Raw, 7)], "Shipment two"));
        var start = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
        var leg = await f.SendAsync<TransportInput, TransportResult>("Warehouse Officer", "/api/v1/transport/legs", new("SC14", "Road", start, start.AddHours(4), 200, 8, null, "Synthetic distance/rate", [new(null, null, first.Id, .3m, "Quantity share", 3, "unit"), new(null, null, second.Id, .7m, "Quantity share", 7, "unit")]));
        Assert.Equal(16, leg.FuelLitres); Assert.Equal("Estimated", leg.EvidenceStatus);
        using var manager = f.Client("Manager"); var totals = await manager.GetFromJsonAsync<IndicatorDto[]>("/api/v1/sustainability/indicators?from=2026-11-01T00:00:00Z&to=2026-11-03T00:00:00Z");
        Assert.Equal(16, Assert.Single(totals!).Quantity);
        using var warehouse = f.Client("Warehouse Officer");
        var shipment = await warehouse.GetFromJsonAsync<IndicatorDto[]>($"/api/v1/sustainability/indicators?from=2026-11-01T00:00:00Z&to=2026-11-03T00:00:00Z&movementId={first.Id}");
        Assert.Equal(4.8m, Assert.Single(shipment!).Quantity); Assert.Equal(1.6m, shipment![0].PerUnit); await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task Energy_conversion_requires_a_documented_factor_and_keeps_source_references()
    {
        await using var f = await PostgresFixture.CreateAsync(); await f.OpenStockAsync(f.Raw, 10, 10);
        var movement = await f.SendAsync<MovementInput, MovementResult>("Warehouse Officer", "/api/v1/stock-movements", new("Transfer", f.A, f.B, [new(f.Raw, 10)], "Synthetic shipment"));
        var start = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero); var end = start.AddHours(4);
        var leg = await f.SendAsync<TransportInput, TransportResult>("Warehouse Officer", "/api/v1/transport/legs", new("Conversion", "Road", start, end, 200, 8, null, "Synthetic estimate", [new(null, null, movement.Id, 1, "One shipment", 10, "unit")]));
        using var client = f.Client("Warehouse Officer"); var url = $"/api/v1/sustainability/indicators?from=2026-11-01T00:00:00Z&to=2026-11-03T00:00:00Z&legId={leg.Id}&convertToUnit=kWh";
        var missing = Assert.Single((await client.GetFromJsonAsync<IndicatorDto[]>(url))!);
        Assert.Null(missing.Quantity); Assert.Equal(0, missing.UnknownSources); Assert.Equal(1, missing.MissingFactorSources);
        var factor = await f.SendAsync<FactorInput, EntityResult>("Warehouse Officer", "/api/v1/energy/factors", new("Fuel", "L", "kWh", 10, "Synthetic documented coefficient; not a real fuel claim", "test-v1", new(2026, 1, 1), null));
        var measured = await f.SendAsync<ObservationInput, EntityResult>("Warehouse Officer", "/api/v1/energy/observations", new("Fuel", "L", start, end, "Measured", 16, null, null, "Measured-conversion", "Synthetic measured fuel", leg.ObservationId, 1, factor.Id, [new(null, null, leg.Id, 16, "Same journey")]));
        var converted = Assert.Single((await client.GetFromJsonAsync<IndicatorDto[]>(url))!);
        Assert.Equal(160, converted.Quantity); Assert.Equal(0, converted.MissingFactorSources); Assert.Contains(measured.Id, converted.SourceIds!); Assert.NotNull(converted.QueriedAtUtc);
        Assert.DoesNotContain(leg.ObservationId, converted.SourceIds!); await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task Client_reads_include_user_roles_order_dates_and_scoped_energy_sources()
    {
        await using var f = await PostgresFixture.CreateAsync();
        using var admin = f.Client("Administrator");
        var users = (await admin.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/users?page=1&pageSize=100")).GetProperty("items");
        Assert.Contains(users.EnumerateArray(), x => x.GetProperty("id").GetGuid() == f.Subject("Accountant")
            && x.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).SequenceEqual(new[] { "Accountant", "Employee" }));

        var supplier = await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "TEST-DATE", "Synthetic supplier", "demo"));
        var order = await f.SendAsync<OrderInput, OrderDto>("Purchasing Officer", "/api/v1/orders", new(null, null, "TEST-DATE-PO", "Purchase", supplier.Id, [new(f.Raw, 1, 10, .2m)]));
        Assert.NotNull(order.CreatedAt);
        var opening = await f.OpenStockAsync(f.Raw, 2, 5);
        using var stock = f.Client("Warehouse Officer");
        var lines = (await stock.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/stock-movements?page=1&pageSize=100")).GetProperty("items");
        Assert.Contains(lines.EnumerateArray(), x => x.GetProperty("movementId").GetGuid() == opening.Id && x.GetProperty("movementKind").GetString() == "In");

        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); var end = start.AddMonths(1);
        var source = await f.SendAsync<ObservationInput, EntityResult>("Warehouse Officer", "/api/v1/energy/observations", new("Electricity", "kWh", start, end, "Estimated", 50, null, null, "LIST", "Synthetic estimate", null, null, null, [new(null, f.A, null, 50, "Warehouse scope")]));
        using var warehouse = f.Client("Warehouse Officer");
        var visible = (await warehouse.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/energy/observations?page=1&pageSize=100")).GetProperty("items");
        var row = Assert.Single(visible.EnumerateArray(), x => x.GetProperty("id").GetGuid() == source.Id);
        Assert.True(row.GetProperty("active").GetBoolean()); Assert.Equal(50, row.GetProperty("allocations")[0].GetProperty("quantity").GetDecimal());
        using var planner = f.Client("Production Planner");
        var hidden = (await planner.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/energy/observations?page=1&pageSize=100")).GetProperty("items");
        Assert.DoesNotContain(hidden.EnumerateArray(), x => x.GetProperty("id").GetGuid() == source.Id);
    }
}
