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
    public async Task Erp_tools_use_current_actor_and_ai_writes_stay_proposals_until_confirmed()
    {
        await using var f = await PostgresFixture.CreateAsync();
        await using var scope = f.Scope("Employee");
        var tools = scope.ServiceProvider.GetRequiredService<IErpTools>();
        var employee = await f.Admin.Set<Employee>().SingleAsync(x => x.UserId == f.Subject("Employee"));
        var own = await tools.GetOwnLeaveContextAsync(2026, default);
        Assert.Contains($"employee:{employee.Id:D}", own.Sources!);
        var denied = await Assert.ThrowsAsync<DomainException>(() => tools.GetFinancialSummaryAsync(default));
        Assert.Equal(403, denied.Status);
        var noPurchase = await Assert.ThrowsAsync<DomainException>(() => tools.ProposePurchaseDraftAsync(new(Guid.NewGuid(), new(Guid.NewGuid(), [new(f.Raw, 1, 1, 0)])), default));
        Assert.Equal(403, noPurchase.Status);
        var proposal = await tools.ProposeOwnLeaveAsync(new(Guid.NewGuid(), new(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 8), "Annual")), default);
        Assert.Equal("Pending", proposal.Status);
        Assert.False(await f.Admin.Set<LeaveRequest>().AnyAsync());
        var unknown = await Assert.ThrowsAsync<DomainException>(() => tools.RequestOwnLeaveAsync(new(Guid.NewGuid(), 1), default));
        Assert.Equal(404, unknown.Status);
        Assert.False(await f.Admin.Set<OrderRecord>().AnyAsync());
    }

    [PostgresFact]
    public async Task Ai_purchase_draft_runs_only_on_owner_confirmation_through_normal_commerce_rules()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var supplier = await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "AI-SUP", "Synthetic supplier", "demo"));
        var proposal = await f.SendAsync<PurchaseDraftProposalInput, ProposalDto>("Purchasing Officer", "/api/v1/ai/proposals/purchase-draft", new(supplier.Id, [new(f.Raw, 5, 10, .2m)]));
        Assert.Equal(("CreatePurchaseDraft", "Pending", 1L), (proposal.Action, proposal.Status, proposal.Version));
        Assert.False(await f.Admin.Set<OrderRecord>().AnyAsync());

        using var manager = f.Client("Manager");
        Assert.Equal(HttpStatusCode.NotFound, (await manager.PostAsJsonAsync($"/api/v1/ai/proposals/{proposal.Id}/confirm", new VersionInput(1))).StatusCode);
        using var owner = f.Client("Purchasing Officer");
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync($"/api/v1/ai/proposals/{proposal.Id}/confirm", new VersionInput(7))).StatusCode);
        Assert.False(await f.Admin.Set<OrderRecord>().AnyAsync());

        var confirmed = await (await owner.PostAsJsonAsync($"/api/v1/ai/proposals/{proposal.Id}/confirm", new VersionInput(1))).Content.ReadFromJsonAsync<ProposalDto>();
        Assert.Equal("Executed", confirmed!.Status);
        var order = await f.Admin.Set<OrderRecord>().AsNoTracking().SingleAsync();
        Assert.Equal((order.Id, "Draft", "Purchase", supplier.Id, 50m), (confirmed.ResultId!.Value, order.Status, order.Kind, order.PartnerId, order.Net));
        Assert.Equal(f.Subject("Purchasing Officer"), order.CreatedBy);

        var replay = await owner.PostAsJsonAsync($"/api/v1/ai/proposals/{proposal.Id}/confirm", new VersionInput(1));
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(1, await f.Admin.Set<OrderRecord>().CountAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync($"/api/v1/ai/proposals/{proposal.Id}/reject", new VersionInput(2))).StatusCode);
        var listed = await owner.GetFromJsonAsync<PageDto<ProposalDto>>("/api/v1/ai/proposals");
        Assert.Equal("Executed", Assert.Single(listed!.Items).Status);
        Assert.Empty((await manager.GetFromJsonAsync<PageDto<ProposalDto>>("/api/v1/ai/proposals"))!.Items);
        Assert.Equal(1, await f.Admin.Set<AuditEvent>().CountAsync(x => x.Operation == "AiCreatePurchaseDraft" && x.Outcome == "Succeeded"));
        await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task Ai_leave_proposal_rejects_expired_tampered_rejected_and_revoked_confirmations()
    {
        await using var f = await PostgresFixture.CreateAsync();
        using var employee = f.Client("Employee");
        async Task<ProposalDto> Propose(int day) => await f.SendAsync<LeaveInput, ProposalDto>("Employee", "/api/v1/ai/proposals/own-leave", new(new DateOnly(2026, 12, day), new DateOnly(2026, 12, day), "Annual"));
        async Task<(HttpStatusCode Status, string Body)> Confirm(ProposalDto p)
        {
            var response = await employee.PostAsJsonAsync($"/api/v1/ai/proposals/{p.Id}/confirm", new VersionInput(p.Version));
            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        var expired = await Propose(7);
        await f.Admin.Database.ExecuteSqlInterpolatedAsync($"UPDATE erp.ai_proposals SET expires_at = now() - interval '1 minute' WHERE id = {expired.Id}");
        var late = await Confirm(expired);
        Assert.Equal(HttpStatusCode.Conflict, late.Status); Assert.Contains("proposal_expired", late.Body);

        var tampered = await Propose(8);
        await f.Admin.Database.ExecuteSqlInterpolatedAsync($"UPDATE erp.ai_proposals SET payload = replace(payload, '2026-12-08', '2026-12-31') WHERE id = {tampered.Id}");
        var changed = await Confirm(tampered);
        Assert.Equal(HttpStatusCode.Conflict, changed.Status); Assert.Contains("proposal_tampered", changed.Body);

        var rejected = await Propose(9);
        Assert.Equal(HttpStatusCode.OK, (await employee.PostAsJsonAsync($"/api/v1/ai/proposals/{rejected.Id}/reject", new VersionInput(1))).StatusCode);
        var afterReject = await Confirm(rejected);
        Assert.Equal(HttpStatusCode.Conflict, afterReject.Status);

        var revoked = await Propose(10);
        await f.Admin.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM erp.user_roles WHERE user_id = {f.Subject("Employee")}");
        Assert.Equal(HttpStatusCode.Forbidden, (await Confirm(revoked)).Status);
        Assert.False(await f.Admin.Set<LeaveRequest>().AnyAsync());
        var roleId = await f.Admin.Set<Role>().Where(x => x.Name == "Employee").Select(x => x.Id).SingleAsync();
        await f.Admin.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO erp.user_roles(user_id, role_id) VALUES ({f.Subject("Employee")}, {roleId})");

        var ok = await Confirm(revoked);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        var leave = await f.Admin.Set<LeaveRequest>().AsNoTracking().SingleAsync();
        var own = await f.Admin.Set<Employee>().SingleAsync(x => x.UserId == f.Subject("Employee"));
        Assert.Equal((own.Id, "Pending", new DateOnly(2026, 12, 10)), (leave.EmployeeId, leave.Status, leave.StartDate));
        Assert.Equal(1, await f.Admin.Set<AiProposal>().CountAsync(x => x.Status == "Executed" && x.ResultId == leave.Id));
        await f.AssertIntegrityAsync();
    }
}
