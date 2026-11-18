using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using YusufErp.Api.Domain;
using YusufErp.Api.Persistence;
using YusufErp.Contracts.Erp;

namespace YusufErp.Api.Tests;

[Trait("Category", "PostgreSQL")]
public sealed class PostgresIntegrationContractTests
{
    [PostgresFact]
    public async Task Accountant_can_trace_journal_lines_and_both_sides_of_a_reversal()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var asset = await f.Admin.Set<Account>().SingleAsync(x => x.Code == "INVENTORY");
        var posted = await f.SendAsync<JournalInput, EntityResult>("Accountant", "/api/v1/journals",
            new("DEMO-J1", [new(f.Cash, 12.34m, 0), new(asset.Id, 0, 12.34m)], "Contract test"));
        var reversal = await f.SendAsync<ReversalInput, EntityResult>("Accountant", $"/api/v1/journals/{posted.Id}/reversal", new("Correction"));
        using var client = f.Client("Accountant");
        var list = await client.GetFromJsonAsync<PageDto<JournalSummary>>($"/api/v1/journals?sourceId={posted.Id}&pageSize=1");
        Assert.Equal(2, list!.Total);
        Assert.Single(list.Items);
        var detail = await client.GetFromJsonAsync<JournalDetail>($"/api/v1/journals/{posted.Id}");
        Assert.Equal(reversal.Id, detail!.Journal.ReversedBy);
        Assert.Equal(12.34m, detail.Journal.Debit);
        Assert.Equal(detail.Journal.Debit, detail.Journal.Credit);
        Assert.Contains(detail.Lines, x => x.AccountCode == "CASH" && x.Debit == 12.34m);
        var reverse = await client.GetFromJsonAsync<JournalDetail>($"/api/v1/journals/{reversal.Id}");
        Assert.Equal(posted.Id, reverse!.Journal.ReversalOf);
        Assert.Contains(reverse.Lines, x => x.AccountCode == "CASH" && x.Credit == 12.34m);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/journals/{Guid.NewGuid()}")).StatusCode);
        using var manager = f.Client("Manager");
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/v1/journals")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/v1/journals/{posted.Id}")).StatusCode);
    }

    [PostgresFact]
    public async Task Material_estimate_prices_the_full_requirement_at_warehouse_average_even_with_shortage()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var recipe = await f.SendAsync<RecipeInput, EntityResult>("Production Planner", "/api/v1/recipes",
            new(f.Finished, "v1", 2, 3, [new(f.Raw, 1)]));
        using var planner = f.Client("Production Planner");
        var url = $"/api/v1/production/requirements?recipeId={recipe.Id}&warehouseId={f.A}&quantity=5";
        var empty = Assert.Single((await planner.GetFromJsonAsync<MaterialRequirement[]>(url))!);
        Assert.Null(empty.PlannedCost);
        await f.OpenStockAsync(f.Raw, 1, 1);
        await f.OpenStockAsync(f.Raw, 2, 2);
        var requestId = Guid.NewGuid();
        var input = new PlanInput("PLAN-COST", recipe.Id, f.A, 5);
        var plan = await f.SendAsync<PlanInput, PlanResult>("Production Planner", "/api/v1/production-orders", input, requestId);
        var requirement = Assert.Single(plan.Requirements);
        Assert.Equal(8.33m, requirement.PlannedCost);
        Assert.Equal(2m, requirement.Shortage);
        Assert.Equal(requirement, Assert.Single((await planner.GetFromJsonAsync<MaterialRequirement[]>(url))!));
        await f.OpenStockAsync(f.Raw, 1, 9);
        var replay = await f.SendAsync<PlanInput, PlanResult>("Production Planner", "/api/v1/production-orders", input, requestId);
        Assert.Equal(requirement, Assert.Single(replay.Requirements));
        Assert.Equal(17.50m, Assert.Single((await planner.GetFromJsonAsync<MaterialRequirement[]>(url))!).PlannedCost);
    }

    [PostgresFact]
    public async Task Erp_tools_use_current_actor_and_leave_unconfirmed_writes_closed()
    {
        await using var f = await PostgresFixture.CreateAsync();
        await using var scope = f.Scope("Employee");
        var tools = scope.ServiceProvider.GetRequiredService<IErpTools>();
        var employee = await f.Admin.Set<Employee>().SingleAsync(x => x.UserId == f.Subject("Employee"));
        var own = await tools.GetOwnLeaveContextAsync(2026, default);
        Assert.Contains($"employee:{employee.Id:D}", own.Sources!);
        var denied = await Assert.ThrowsAsync<DomainException>(() => tools.GetFinancialSummaryAsync(default));
        Assert.Equal(403, denied.Status);
        var proposal = new ProposalReference(Guid.NewGuid(), 1);
        var purchase = await Assert.ThrowsAsync<DomainException>(() => tools.CreatePurchaseDraftAsync(proposal, default));
        var leave = await Assert.ThrowsAsync<DomainException>(() => tools.RequestOwnLeaveAsync(proposal, default));
        Assert.Equal("ai_confirmation_contract_pending", purchase.Code);
        Assert.Equal(purchase.Code, leave.Code);
        Assert.False(await f.Admin.Set<OrderRecord>().AnyAsync());
        Assert.False(await f.Admin.Set<LeaveRequest>().AnyAsync());
    }
}
