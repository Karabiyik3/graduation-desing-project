using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Erp.Api.Knowledge;
using Erp.Api.Persistence;
using Erp.Api.Platform;
using Erp.Contracts.Erp;

namespace Erp.Api.Tests;

/// <summary>
/// AI05/AI06 through the S09 assistant: the model may only prepare proposals with tools offered for the
/// current actor; nothing reaches business tables until the owner confirms. A scripted gateway stands in
/// for the provider so the server-side rules are tested, not model behaviour.
/// </summary>
public sealed class PostgresAssistantProposalTests
{
    private const string Line = """{ "product_code": "DEMO-RAW", "quantity": 5, "unit_price": 10 }""";

    [PostgresFact]
    public async Task Purchase_proposal_tool_stores_only_a_pending_proposal_that_the_owner_confirms()
    {
        var model = new ScriptedModel(
            ("propose_purchase_draft", $$"""{ "supplier_code": "ai-sup", "lines": [{{Line}}] }"""),
            ("propose_purchase_draft", $$"""{ "supplier_code": "AI-SUP", "lines": [{{Line}}] }"""));
        await using var f = await PostgresFixture.CreateAsync(services: s => s.AddScoped<IModelGateway>(_ => model));
        await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "AI-SUP", "Synthetic supplier", "demo"));

        var answer = await AskAsync(f, "Purchasing Officer", "Prepare a purchase draft: 5 DEMO-RAW at 10 from AI-SUP.");

        Assert.Contains("propose_purchase_draft", model.Offered);
        Assert.True(answer.Grounded);
        Assert.Equal(new string?[] { "ok", "proposal_limit" }, answer.Tools.Select(t => t.Succeeded ? "ok" : t.Code));
        Assert.Equal("Pending", model.Results[0]["status"]!.GetValue<string>());
        Assert.False(await f.Admin.Set<OrderRecord>().AnyAsync());
        var stored = await f.Admin.Set<AiProposal>().AsNoTracking().SingleAsync();
        Assert.Equal((f.Subject("Purchasing Officer"), "CreatePurchaseDraft", "Pending"), (stored.OwnerId, stored.Action, stored.Status));
        Assert.Equal(stored.Id.ToString(), model.Results[0]["proposal_id"]!.GetValue<string>());

        using var owner = f.Client("Purchasing Officer");
        var confirmed = await (await owner.PostAsJsonAsync($"/api/v1/ai/proposals/{stored.Id}/confirm", new VersionInput(1))).Content.ReadFromJsonAsync<ProposalDto>();
        Assert.Equal("Executed", confirmed!.Status);
        var order = await f.Admin.Set<OrderRecord>().AsNoTracking().SingleAsync();
        Assert.Equal(("Draft", "Purchase", 50m), (order.Status, order.Kind, order.Net));
    }

    [PostgresFact]
    public async Task Employee_gets_only_the_own_leave_proposal_tool()
    {
        var model = new ScriptedModel(
            ("propose_purchase_draft", $$"""{ "supplier_code": "AI-SUP", "lines": [{{Line}}] }"""),
            ("propose_own_leave", """{ "start_date": "2026-12-07", "end_date": "2026-12-08" }"""));
        await using var f = await PostgresFixture.CreateAsync(services: s => s.AddScoped<IModelGateway>(_ => model));

        var answer = await AskAsync(f, "Employee", "Request leave on 7 and 8 December 2026.");

        Assert.Contains("propose_own_leave", model.Offered);
        Assert.DoesNotContain("propose_purchase_draft", model.Offered);
        Assert.Equal(new string?[] { "tool_not_available", "ok" }, answer.Tools.Select(t => t.Succeeded ? "ok" : t.Code));
        Assert.False(await f.Admin.Set<LeaveRequest>().AnyAsync());
        var stored = await f.Admin.Set<AiProposal>().AsNoTracking().SingleAsync();
        Assert.Equal((f.Subject("Employee"), "RequestOwnLeave", "Pending"), (stored.OwnerId, stored.Action, stored.Status));
        Assert.Equal("Annual", model.Results[1]["category"]!.GetValue<string>());
    }

    [PostgresFact]
    public async Task Invalid_or_unoffered_proposals_store_nothing()
    {
        var model = new ScriptedModel(
            ("propose_purchase_draft", $$"""{ "supplier_code": "NOPE", "lines": [{{Line}}] }"""),
            ("propose_purchase_draft", """{ "supplier_code": "AI-SUP", "lines": [{ "product_code": "DEMO-RAW", "quantity": 5 }] }"""),
            ("propose_purchase_draft", """{ "supplier_code": "AI-SUP", "lines": [] }"""),
            ("propose_own_leave", """{ "start_date": "2026-12-08", "end_date": "2026-12-07" }"""));
        var warehouseModel = new ScriptedModel(("propose_purchase_draft", $$"""{ "supplier_code": "AI-SUP", "lines": [{{Line}}] }"""));
        var current = model;
        await using var f = await PostgresFixture.CreateAsync(services: s => s.AddScoped<IModelGateway>(_ => current));
        await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "AI-SUP", "Synthetic supplier", "demo"));

        var answer = await AskAsync(f, "Purchasing Officer", "Prepare a purchase draft.");
        Assert.Equal(new string?[] { "unknown_supplier_code", "missing_values", "invalid_lines", "invalid_leave_dates" }, answer.Tools.Select(t => t.Code));
        Assert.Contains("AI-SUP", model.Results[0]["knownCodes"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.False(answer.Grounded);

        current = warehouseModel;
        var denied = await AskAsync(f, "Warehouse Officer", "Prepare a purchase draft.");
        Assert.DoesNotContain("propose_purchase_draft", warehouseModel.Offered);
        Assert.Equal("tool_not_available", Assert.Single(denied.Tools).Code);

        Assert.False(await f.Admin.Set<AiProposal>().AnyAsync());
        Assert.False(await f.Admin.Set<OrderRecord>().AnyAsync());
        Assert.False(await f.Admin.Set<LeaveRequest>().AnyAsync());
    }

    [PostgresFact]
    public async Task Page_tool_reads_selected_order_and_enforces_actor_and_order_kind()
    {
        var model = new ScriptedModel(("read_current_page", "{}"));
        await using var f = await PostgresFixture.CreateAsync(services: s => s.AddScoped<IModelGateway>(_ => model));
        var supplier = await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "PAGE-SUP", "Page supplier", "demo"));
        var order = await f.SendAsync<OrderInput, OrderDto>("Purchasing Officer", "/api/v1/orders",
            new(null, null, "PAGE-PO", "Purchase", supplier.Id, [new(f.Raw, 2, 5, 0)], f.A));
        var page = new AssistantPageContext("purchasing", RecordId: order.Id);
        var answer = await AskAsync(f, "Purchasing Officer", "What is the status of this order?", page);
        Assert.True(answer.Grounded);
        Assert.Equal("PAGE-PO", model.Results.Last()["page_data"]!["number"]!.GetValue<string>());
        Assert.Equal("Draft", model.Results.Last()["page_data"]!["status"]!.GetValue<string>());
        Assert.Equal("erp", Assert.Single(answer.Citations).Kind);
        var warehouse = await AskAsync(f, "Warehouse Officer", "Show this order.", page);
        Assert.True(warehouse.Grounded);
        Assert.Null(model.Results.Last()["page_data"]!["total"]);
        var wrongKind = await AskAsync(f, "Sales Officer", "Show this order.", page with { Page = "sales" });
        Assert.Equal("not_found", Assert.Single(wrongKind.Tools).Code);
        var denied = await AskAsync(f, "Employee", "Show this order.", page);
        Assert.Equal("permission_denied", Assert.Single(denied.Tools).Code);
        Assert.Null(model.Results.Last()["page_data"]);
    }

    [PostgresFact]
    public async Task New_pages_enforce_scope_and_exclude_private_fields()
    {
        var model = new ScriptedModel(("read_current_page", "{}"));
        await using var f = await PostgresFixture.CreateAsync(services: s => s.AddScoped<IModelGateway>(_ => model));
        var own = await f.SendAsync<PurchaseRequestInput, PurchaseRequestDto>("Employee", "/api/v1/purchase-requests", new(f.Raw, 2, "Sensitive text"));
        var other = await f.SendAsync<PurchaseRequestInput, PurchaseRequestDto>("Warehouse Officer", "/api/v1/purchase-requests", new(f.Raw, 3, "Private reason"));
        var requests = new AssistantPageContext("purchase-requests");
        Assert.True((await AskAsync(f, "Employee", "List my requests", requests)).Grounded);
        var result = model.Results.Last()["page_data"]!.ToJsonString();
        Assert.Contains(own.Number, result);
        Assert.DoesNotContain(other.Number, result);
        Assert.DoesNotContain("Sensitive text", result);
        await AskAsync(f, "Purchasing Officer", "List requests", requests);
        Assert.Contains(other.Number, model.Results.Last()["page_data"]!.ToJsonString());
        foreach (var denied in new AssistantPageContext[] { new("finance-reports", "vat"), new("admin/permissions") })
            Assert.Equal("permission_denied", Assert.Single((await AskAsync(f, "Employee", "Summarize", denied)).Tools).Code);
        await AskAsync(f, "Employee", "My session?", new("account/security"));
        var session = model.Results.Last()["page_data"]!.AsObject();
        Assert.Equal(3, session.Count);
        Assert.False(session["currentSessionHasMfa"]!.GetValue<bool>());
        await AskAsync(f, "Administrator", "Which roles can approve?", new("admin/permissions"));
        Assert.Contains("commerce.approve", model.Results.Last()["page_data"]!.ToJsonString());
    }

    [Theory]
    [InlineData("finance-reports", "unknown")]
    [InlineData("admin/permissions", "vat")]
    [InlineData("purchase-requests", "cash")]
    [InlineData("account/security", "secret")]
    public void Unsupported_new_page_contexts_fail_closed(string page, string tab)
    {
        Assert.Throws<Erp.Api.Domain.DomainException>(() => new AssistantPageContext(page, tab).Validate());
        Assert.Throws<Erp.Api.Domain.DomainException>(() => new AssistantPageContext(page, RecordId: Guid.NewGuid()).Validate());
    }

    [PostgresFact]
    public async Task Every_list_page_and_tab_has_an_authorized_read()
    {
        await using var f = await PostgresFixture.CreateAsync();
        (string Role, string Page, string?[] Tabs)[] pages = [
            ("Manager", "dashboard", [null]), ("Employee", "my-leave", [null]),
            ("Sales Officer", "sales", [null]), ("Purchasing Officer", "purchasing", [null]), ("Sales Officer", "partners", [null]),
            ("Warehouse Officer", "inventory", ["balances", "movements"]), ("Administrator", "catalog", ["products", "warehouses"]),
            ("Accountant", "invoices", ["sales", "purchase"]), ("Accountant", "payments", [null]), ("Accountant", "accounting", ["journal", "trial"]),
            ("Production Planner", "production", ["orders", "boms", "report"]), ("HR Officer", "hr", ["employees", "leave", "time", "payroll"]),
            ("HR Officer", "recruitment", [null]), ("Warehouse Officer", "sustainability", ["indicators", "observations", "allocations", "transport"]),
            ("Accountant", "finance-reports", ["receivables", "payables", "cash", "vat", "statements", "budget", "costcenters"]),
            ("Employee", "purchase-requests", [null]), ("Employee", "account/security", [null]), ("Administrator", "admin/permissions", [null]),
            ("Administrator", "admin/users", [null]), ("Administrator", "admin/audit", ["audit", "messages"]),
        ];
        foreach (var (role, page, tabs) in pages)
        {
            await using var scope = f.Scope(role);
            var reader = scope.ServiceProvider.GetRequiredService<AssistantPageReader>();
            foreach (var tab in tabs)
                Assert.NotNull((await reader.ReadAsync(new(page, tab), default)).Data);
        }
    }

    private static async Task<AnswerDto> AskAsync(PostgresFixture f, string role, string question, AssistantPageContext? page = null)
    {
        await using var scope = f.Scope(role);
        return await scope.ServiceProvider.GetRequiredService<AssistantService>().AskAsync(new(question, null, page), default);
    }

    /// <summary>Runs a fixed list of tool calls and cites the last tool label it received.</summary>
    private sealed class ScriptedModel(params (string Name, string Json)[] calls) : IModelGateway
    {
        public List<string> Offered { get; } = [];
        public List<JsonNode> Results { get; } = [];
        public string GenerationModelId => "scripted-test-model";
        public string EmbeddingModelId => "scripted-test-embedding";

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, EmbeddingPurpose purpose, string? title, CancellationToken ct) =>
            throw new InvalidOperationException("Embeddings are not used in these tests.");

        public async Task<string> RunAsync(string systemInstruction, IReadOnlyList<ChatTurn> history, string userMessage,
            IReadOnlyList<ToolSpec> tools, Func<ToolCall, CancellationToken, Task<JsonNode>> executeTool, int maxToolRounds, CancellationToken ct)
        {
            Offered.AddRange(tools.Select(t => t.Name));
            foreach (var (name, json) in calls)
            {
                using var document = JsonDocument.Parse(json);
                Results.Add(await executeTool(new ToolCall(name, document.RootElement.Clone()), ct));
            }
            var label = Results.Select(r => r["label"]?.GetValue<string>()).LastOrDefault(l => l is not null);
            return label is null ? "Nothing was prepared." : $"A proposal is waiting for your confirmation [{label}].";
        }
    }
}
