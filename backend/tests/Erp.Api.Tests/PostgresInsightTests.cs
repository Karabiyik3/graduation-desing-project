using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Erp.Api.Knowledge;
using Erp.Contracts.Erp;

namespace Erp.Api.Tests;

/// <summary>B16 forecasts, B17 anomaly/audit reads and narratives on real PostgreSQL with synthetic data.</summary>
public sealed class PostgresInsightTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [PostgresFact]
    public async Task Stock_forecast_uses_recent_outflow_and_latest_approved_purchase()
    {
        await using var f = await PostgresFixture.CreateAsync();
        await f.OpenStockAsync(f.Raw, 40, 5);
        await f.SendAsync<MovementInput, MovementResult>("Warehouse Officer", "/api/v1/stock-movements", new("Out", f.A, null, [new(f.Raw, 30)], "Synthetic consumption"));
        var supplier = await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "FC-SUP", "Synthetic supplier", "demo"));
        var order = await f.SendAsync<OrderInput, OrderDto>("Purchasing Officer", "/api/v1/orders", new(null, null, "FC-PO", "Purchase", supplier.Id, [new(f.Raw, 1, 7.5m, .2m)]));
        order = await f.SendAsync<VersionInput, OrderDto>("Purchasing Officer", $"/api/v1/purchase-orders/{order.Id}/submit", new(order.Version));
        await f.SendAsync<DecisionInput, OrderDto>("Manager", $"/api/v1/purchase-orders/{order.Id}/decision", new(order.Version, true, "Synthetic approval"));

        using var client = f.Client("Warehouse Officer");
        var forecast = (await client.GetFromJsonAsync<StockForecastDto>("/api/v1/insights/stock-forecast?windowDays=30", Web))!;
        var raw = Assert.Single(forecast.Rows, r => r.ProductId == f.Raw && r.WarehouseId == f.A);
        // 10 on hand, 30 out in 30 days -> 1/day, 10 days cover, reorder level 10 -> Critical; 30 days + 10 reorder - 10 = 30.
        Assert.Equal((10m, 1m, 10m, "Critical", 30m), (raw.OnHand, raw.AverageDailyUse, raw.DaysOfCover!.Value, raw.Status, raw.SuggestedQuantity));
        Assert.Equal(("FC-SUP", 7.5m), (raw.SupplierCode, raw.LastUnitPrice!.Value));

        Assert.Equal(HttpStatusCode.Forbidden, (await f.Client("HR Officer").GetAsync("/api/v1/insights/stock-forecast")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.GetAsync("/api/v1/insights/stock-forecast?windowDays=3")).StatusCode);
    }

    [PostgresFact]
    public async Task Cash_flow_and_anomalies_follow_invoices_prices_scrap_and_permissions()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var supplier = await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "AN-SUP", "Synthetic supplier", "demo", PaymentTermDays: 45));
        async Task<(OrderDto Order, InvoiceResult? Invoice)> Purchase(string number, decimal quantity, decimal price, bool complete)
        {
            var order = await f.SendAsync<OrderInput, OrderDto>("Purchasing Officer", "/api/v1/orders", new(null, null, number, "Purchase", supplier.Id, [new(f.Raw, quantity, price, .2m)]));
            if (!complete) return (order, null);
            order = await f.SendAsync<VersionInput, OrderDto>("Purchasing Officer", $"/api/v1/purchase-orders/{order.Id}/submit", new(order.Version));
            order = await f.SendAsync<DecisionInput, OrderDto>("Manager", $"/api/v1/purchase-orders/{order.Id}/decision", new(order.Version, true, "Synthetic approval"));
            using var reader = f.Client("Purchasing Officer");
            var line = (await reader.GetFromJsonAsync<OrderDetail>($"/api/v1/orders/{order.Id}", Web))!.Lines[0];
            var receipt = await f.SendAsync<FulfilmentInput, FulfilmentResult>("Warehouse Officer", $"/api/v1/purchase-orders/{order.Id}/receipts", new(order.Version, f.A, [new(line.Id, quantity)]));
            var invoice = await f.SendAsync<InvoiceInput, InvoiceResult>("Accountant", "/api/v1/invoices", new(number + "-INV", "Purchase", supplier.Id, order.Id, receipt.Id, receipt.OrderVersion, [new(f.Raw, quantity, price, .2m)]));
            return (order, invoice);
        }
        var first = await Purchase("AN-PO-1", 10, 10, true);
        await Purchase("AN-PO-2", 10, 10, true);         // same partner and total as AN-PO-1: possible duplicate
        await Purchase("AN-PO-3", 5, 10.4m, false);
        var outlier = await Purchase("AN-PO-4", 5, 18, false); // +80% vs median 10
        await f.SendAsync<PaymentInput, PaymentResult>("Accountant", "/api/v1/payments", new(supplier.Id, f.Cash, 20, [new(first.Invoice!.Id, 20)]));

        using var accountant = f.Client("Accountant");
        var cash = (await accountant.GetFromJsonAsync<CashFlowDto>("/api/v1/insights/cash-flow", Web))!;
        // Cash paid 20; two invoices of 120 due in 45 days, 20 already paid -> 220 payable in the 60-day window.
        Assert.Equal(-20m, cash.OpeningCash);
        Assert.Equal((0m, 0m), (cash.Buckets[0].Payables, cash.Buckets[0].Receivables));
        Assert.Equal((220m, 2, -240m), (cash.Buckets[1].Payables, cash.Buckets[1].PayableCount, cash.Buckets[1].ProjectedBalance));
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Client("Warehouse Officer").GetAsync("/api/v1/insights/cash-flow")).StatusCode);

        var recipe = await f.SendAsync<RecipeInput, EntityResult>("Production Planner", "/api/v1/recipes", new(f.Finished, "1", 1, 1, [new(f.Raw, 2)]));
        var plan = await f.SendAsync<PlanInput, PlanResult>("Production Planner", "/api/v1/production-orders", new("AN-MO", recipe.Id, f.A, 5));
        await f.SendAsync<CompletionInput, CompletionResult>("Production Planner", $"/api/v1/production-orders/{plan.Id}/completion", new(plan.Version, 5, 0, [new(f.Raw, 12)]));

        var forAccountant = (await accountant.GetFromJsonAsync<AnomalyDto[]>("/api/v1/insights/anomalies", Web))!;
        Assert.Contains(forAccountant, a => a.Kind == "UnusualPrice" && a.SourceId == outlier.Order.Id && a.Severity == "High");
        Assert.Contains(forAccountant, a => a.Kind == "PossibleDuplicateInvoice");
        Assert.DoesNotContain(forAccountant, a => a.Kind == "UnexpectedScrap");
        var forPlanner = (await f.Client("Production Planner").GetFromJsonAsync<AnomalyDto[]>("/api/v1/insights/anomalies", Web))!;
        Assert.Equal("UnexpectedScrap", Assert.Single(forPlanner).Kind);
        using var purchaser = f.Client("Purchasing Officer");
        var scoped = (await purchaser.GetFromJsonAsync<AnomalyDto[]>($"/api/v1/insights/anomalies?sourceId={outlier.Order.Id}", Web))!;
        Assert.Equal("UnusualPrice", Assert.Single(scoped).Kind);
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Client("HR Officer").GetAsync("/api/v1/insights/anomalies")).StatusCode);
    }

    [PostgresFact]
    public async Task Narratives_and_audit_tool_only_see_permitted_facts()
    {
        var model = new FactEchoModel();
        await using var f = await PostgresFixture.CreateAsync(services: s => s.AddScoped<IModelGateway>(_ => model));

        using var warehouse = f.Client("Warehouse Officer");
        var briefing = await (await warehouse.PostAsJsonAsync("/api/v1/insights/narratives", new NarrativeInput("dashboard", null, null, null, "en"))).Content.ReadFromJsonAsync<NarrativeDto>(Web);
        Assert.True(briefing!.Grounded);
        Assert.Contains(briefing.Facts, x => x.Title == "Stock forecast");
        Assert.DoesNotContain(briefing.Facts, x => x.Title.StartsWith("Cash flow", StringComparison.Ordinal));
        Assert.DoesNotContain("Cash flow", model.LastFacts, StringComparison.Ordinal);

        using var hr = f.Client("HR Officer");
        var supplier = await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "NA-SUP", "Synthetic supplier", "demo"));
        var order = await f.SendAsync<OrderInput, OrderDto>("Purchasing Officer", "/api/v1/orders", new(null, null, "NA-PO", "Purchase", supplier.Id, [new(f.Raw, 2, 10, .2m)]));
        Assert.Equal(HttpStatusCode.Forbidden, (await hr.PostAsJsonAsync("/api/v1/insights/narratives", new NarrativeInput("purchase-order", order.Id, null, null, null))).StatusCode);
        using var manager = f.Client("Manager");
        var summary = await (await manager.PostAsJsonAsync("/api/v1/insights/narratives", new NarrativeInput("purchase-order", order.Id, null, null, "tr"))).Content.ReadFromJsonAsync<NarrativeDto>(Web);
        Assert.Equal("Purchase order NA-PO", summary!.Facts[0].Title);
        Assert.Contains("Turkish", model.LastSystem, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await manager.PostAsJsonAsync("/api/v1/insights/narratives", new NarrativeInput("payroll", null, null, null, null))).StatusCode);

        await using (var scope = f.Scope("Manager"))
        {
            var audit = await scope.ServiceProvider.GetRequiredService<IErpTools>().GetAuditEventsAsync(new AuditQuery("Order", null, 7, 20), default);
            Assert.Contains(audit.Data, e => e.Operation == "SaveOrder" && e.Actor == "Synthetic Purchasing Officer");
        }
        await using (var scope = f.Scope("HR Officer"))
        {
            var denied = await Assert.ThrowsAsync<Erp.Api.Domain.DomainException>(() => scope.ServiceProvider.GetRequiredService<IErpTools>().GetAuditEventsAsync(new AuditQuery(null, null, 7, 20), default));
            Assert.Equal(403, denied.Status);
        }
    }

    /// <summary>Answers by citing the first fact label it was given; records what it saw.</summary>
    private sealed class FactEchoModel : IModelGateway
    {
        public string LastFacts { get; private set; } = "";
        public string LastSystem { get; private set; } = "";
        public string GenerationModelId => "fact-echo";
        public string EmbeddingModelId => "fact-echo";
        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, EmbeddingPurpose purpose, string? title, CancellationToken ct) => throw new InvalidOperationException();
        public Task<string> RunAsync(string systemInstruction, IReadOnlyList<ChatTurn> history, string userMessage, IReadOnlyList<ToolSpec> tools,
            Func<ToolCall, CancellationToken, Task<JsonNode>> executeTool, int maxToolRounds, CancellationToken ct)
        {
            Assert.Empty(tools);
            (LastSystem, LastFacts) = (systemInstruction, userMessage);
            return Task.FromResult("Summary of the first fact [F1].");
        }
    }
}
