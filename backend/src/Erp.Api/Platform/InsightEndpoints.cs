using Erp.Api.Knowledge;
using Erp.Contracts.Erp;

namespace Erp.Api.Platform;

/// <summary>B16 forecasts, B17 anomaly checks and AI explanations. Permissions are enforced inside IErpTools / the narrator.</summary>
public static class InsightEndpoints
{
    public static void MapInsightEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var insights = app.MapGroup("/api/v1/insights").RequireAuthorization().WithTags("Insights (B16/B17)");
        insights.MapGet("/stock-forecast", async (IErpTools tools, int windowDays = 30, CancellationToken ct = default) => (await tools.GetStockForecastAsync(windowDays, ct)).Data)
            .WithName("StockForecast").WithSummary("Days of cover, projected stock-out and suggested quantity per product and warehouse.").ProducesProblem(403).ProducesProblem(422);
        insights.MapGet("/cash-flow", async (IErpTools tools, CancellationToken ct) => (await tools.GetCashFlowForecastAsync(ct)).Data)
            .WithName("CashFlowForecast").WithSummary("30/60/90-day cash projection from open invoices; finance permission only.").ProducesProblem(403);
        insights.MapGet("/anomalies", async (IErpTools tools, Guid? sourceId, CancellationToken ct) => (await tools.GetAnomaliesAsync(sourceId, ct)).Data)
            .WithName("Anomalies").WithSummary("Rule-based price, duplicate invoice and scrap checks, filtered by the caller's permissions.").ProducesProblem(403);
        insights.MapPost("/narratives", (NarrativeInput input, InsightNarrator narrator, CancellationToken ct) => narrator.NarrateAsync(input, ct))
            .WithName("Narrative").WithSummary("AI explanation of permitted facts: dashboard, purchase-order, sustainability, stock-forecast, cash-flow, anomalies.")
            .ProducesProblem(403).ProducesProblem(422).ProducesProblem(503);
    }
}
