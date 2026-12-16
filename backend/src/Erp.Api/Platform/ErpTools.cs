using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Identity;
using Erp.Api.Modules;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Platform;

public sealed class ErpTools(ActorAccess access, ReportService reports, ProductionService production, HumanResourcesService hr, CommerceService commerce,
    CommandExecutor executor, ErpDbContext db, TimeProvider time, InsightService insights) : IErpTools
{
    public async Task<ToolResult<StockForecastDto>> GetStockForecastAsync(int windowDays, CancellationToken ct)
    {
        await access.RequireAsync(ct, Capabilities.StockRead);
        var forecast = await insights.StockForecastAsync(windowDays, ct);
        return new(forecast, forecast.AsOfUtc, forecast.Method, [$"stock-movements:last-{windowDays}-days", "stock-balances"]);
    }
    public async Task<ToolResult<CashFlowDto>> GetCashFlowForecastAsync(CancellationToken ct)
    {
        await access.RequireAsync(ct, Capabilities.FinanceRead, Capabilities.FinanceSummary);
        var forecast = await insights.CashFlowAsync(ct);
        return new(forecast, forecast.AsOfUtc, forecast.Method, ["invoices:open", "allocations", "credit-notes", "journal-lines:cash-accounts"]);
    }
    public async Task<ToolResult<AnomalyDto[]>> GetAnomaliesAsync(Guid? sourceId, CancellationToken ct)
    {
        var actor = await access.RequireAsync(ct, InsightService.AnyAnomalyReader);
        // Each rule family is filtered again by the actor's own capabilities inside the service.
        var found = await insights.AnomaliesAsync(actor, sourceId, ct);
        return new(found, time.GetUtcNow(), "Rule-based checks: purchase price vs median, same partner/kind/total invoices, production scrap and material overuse.",
            [.. found.Select(x => $"{x.SourceType}:{x.SourceId:D}").Distinct().Take(20)]);
    }
    public async Task<ToolResult<AuditEventDto[]>> GetAuditEventsAsync(AuditQuery query, CancellationToken ct)
    {
        await access.RequireAsync(ct, Capabilities.Audit);
        return new(await insights.AuditAsync(query, ct), time.GetUtcNow(), "Audit trail rows (who, what, when, outcome); payloads and metadata are not returned.", ["audit-events"]);
    }

    public async Task<ToolResult<PageDto<StockDto>>> GetAvailabilityAsync(Guid? productId, Guid? warehouseId, int page, int pageSize, CancellationToken ct)
    {
        await access.RequireAsync(ct, Capabilities.StockRead);
        return new(await reports.PageAsync(reports.Inventory(productId, warehouseId), page, pageSize, ct), time.GetUtcNow(), "On-hand projection; average cost = inventory value / positive quantity.");
    }
    public async Task<ToolResult<MaterialRequirement[]>> GetMaterialRequirementsAsync(Guid recipeId, Guid warehouseId, decimal quantity, CancellationToken ct)
    {
        await access.RequireAsync(ct, Capabilities.Production, Capabilities.ProductionRead);
        return new(await production.RequirementsAsync(recipeId, warehouseId, quantity, ct), time.GetUtcNow(), "Captured recipe quantity per unit x planned quantity; no stock consumption.", [$"recipe:{recipeId:D}", $"warehouse:{warehouseId:D}"]);
    }
    public async Task<ToolResult<FinanceSummary>> GetFinancialSummaryAsync(CancellationToken ct)
    {
        await access.RequireAsync(ct, Capabilities.FinanceSummary, Capabilities.FinanceRead);
        var summary = new FinanceSummary(await db.Set<Invoice>().CountAsync(ct), await db.Set<Invoice>().SumAsync(x => x.Total, ct), await db.Set<Payment>().CountAsync(ct));
        return new(summary, time.GetUtcNow(), "Posted invoice total and counts only; no payroll, partner or journal detail.", ["/api/v1/dashboard:finance"]);
    }
    public async Task<ToolResult<LeaveContext>> GetOwnLeaveContextAsync(int year, CancellationToken ct)
    {
        var actor = await access.RequireAsync(ct, Capabilities.OwnLeave);
        var employeeId = actor.EmployeeId ?? throw new DomainException(403, "employee_not_linked", "An active linked employee record is required.");
        return new(await hr.LeaveContextAsync(employeeId, year, ct), time.GetUtcNow(), "Annual demo allowance minus approved weekday leave; pending requests do not reduce it.", [$"employee:{employeeId:D}", $"approved-leave-year:{year}"]);
    }
    public async Task<ToolResult<IndicatorDto[]>> GetEnergyIndicatorsAsync(EnergyScope scope, CancellationToken ct)
    {
        var actor = await access.RequireAsync(ct, Capabilities.EnergyRead, Capabilities.EnergyBatch, Capabilities.EnergyWarehouse);
        return new(await reports.IndicatorsAsync(actor, scope.From, scope.To, scope.ProductionOrderId, scope.WarehouseId, scope.LegId, null, null, null, null, ct), time.GetUtcNow(),
            "Active source totals or selected allocations; separate carrier/unit groups. Unknown remains unavailable.");
    }
    public const string PurchaseDraftAction = "CreatePurchaseDraft", OwnLeaveAction = "RequestOwnLeave";
    public static readonly TimeSpan ProposalLifetime = TimeSpan.FromMinutes(15);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record PurchasePayload(string Number, Guid PartnerId, OrderItem[] Lines);

    // Proposals only record intent for the current actor. Model output never carries actor, role, ownership or confirmation.
    public Task<ProposalDto> ProposePurchaseDraftAsync(Command<PurchaseDraftProposalInput> command, CancellationToken ct) =>
        executor.RunAsync("AiProposePurchaseDraft", command, [Capabilities.PurchaseDraft, Capabilities.Purchase], async actor =>
        {
            var input = command.Data;
            Rules.Items(input.Lines); Rules.Distinct(input.Lines.Select(x => x.ProductId));
            foreach (var line in input.Lines) Rules.LineTotal(line.Quantity, line.UnitPrice, line.DemoTaxRate);
            var partner = Rules.Found(await db.Set<Partner>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.PartnerId, ct));
            Rules.Require(partner.Active && partner.Kind == "Supplier", "invalid_order_partner", "Use an active supplier.");
            var number = $"AI-PO-{time.GetUtcNow():yyyyMMdd}-{Guid.NewGuid():N}"[..27].ToUpperInvariant();
            return await StoreAsync(actor, PurchaseDraftAction, new PurchasePayload(number, input.PartnerId, input.Lines), ct);
        }, ct);

    public Task<ProposalDto> ProposeOwnLeaveAsync(Command<LeaveInput> command, CancellationToken ct) =>
        executor.RunAsync("AiProposeOwnLeave", command, [Capabilities.OwnLeave], async actor =>
        {
            Rules.Require(actor.EmployeeId.HasValue, "employee_not_linked", "A linked active employee record is required.", 403);
            Rules.WorkingDays(command.Data.StartDate, command.Data.EndDate);
            Rules.Text(command.Data.Category, 60);
            return await StoreAsync(actor, OwnLeaveAction, command.Data, ct);
        }, ct);

    public Task<OrderDto> CreatePurchaseDraftAsync(ProposalReference proposal, CancellationToken ct) =>
        executor.RunAsync("AiCreatePurchaseDraft", new Command<ProposalReference>(proposal.ProposalId, proposal), [Capabilities.PurchaseDraft, Capabilities.Purchase], async actor =>
        {
            var row = await ClaimAsync(actor, proposal, PurchaseDraftAction, ct);
            var payload = JsonSerializer.Deserialize<PurchasePayload>(row.Payload, Json)!;
            // Normal commerce service: the result is a Draft that still needs submit + authorised approval.
            var order = await commerce.SaveAsync(new OrderInput(null, null, payload.Number, "Purchase", payload.PartnerId, payload.Lines), ct);
            await CompleteAsync(row, order.Id, ct);
            return order;
        }, ct);

    public Task<LeaveDto> RequestOwnLeaveAsync(ProposalReference proposal, CancellationToken ct) =>
        executor.RunAsync("AiRequestOwnLeave", new Command<ProposalReference>(proposal.ProposalId, proposal), [Capabilities.OwnLeave], async actor =>
        {
            var row = await ClaimAsync(actor, proposal, OwnLeaveAction, ct);
            // Employee identity comes from the current actor inside the HR service, never from the payload.
            var leave = await hr.RequestOwnAsync(JsonSerializer.Deserialize<LeaveInput>(row.Payload, Json)!, actor, ct);
            await CompleteAsync(row, leave.Id, ct);
            return leave;
        }, ct);

    public Task<ProposalDto> RejectProposalAsync(ProposalReference proposal, CancellationToken ct) =>
        executor.RunAsync("AiRejectProposal", new Command<ProposalReference>(proposal.ProposalId, proposal), [], async actor =>
        {
            var row = await ClaimAsync(actor, proposal, null, ct, allowExpired: true);
            row.Status = "Rejected"; row.DecidedAt = time.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Dto(row);
        }, ct);

    public static ProposalDto Dto(AiProposal x) => new(x.Id, x.Action, x.Status, x.Payload, x.ExpiresAt, x.Version, x.ResultId, x.CreatedAt, x.DecidedAt);

    private async Task<ProposalDto> StoreAsync<T>(ActorDto actor, string action, T payload, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(payload, Json);
        var now = time.GetUtcNow();
        var row = new AiProposal { OwnerId = actor.Id, Action = action, Payload = json, PayloadHash = Hash(action, json), Status = "Pending", ExpiresAt = now + ProposalLifetime, CreatedAt = now };
        db.Add(row);
        await db.SaveChangesAsync(ct);
        return Dto(row);
    }

    /// <summary>Short lock inside the caller's transaction; nothing here waits for a model or a user.</summary>
    private async Task<AiProposal> ClaimAsync(ActorDto actor, ProposalReference reference, string? action, CancellationToken ct, bool allowExpired = false)
    {
        await db.LockAsync<AiProposal>([reference.ProposalId], ct);
        var row = await db.Set<AiProposal>().FindAsync([reference.ProposalId], ct);
        // Another user's proposal is reported as missing so its existence is not disclosed.
        Rules.Require(row is not null && row.OwnerId == actor.Id, "not_found", "The record was not found.", 404);
        Rules.Require(action is null || row!.Action == action, "proposal_action_mismatch", "The proposal is for a different action.", 409);
        Rules.Require(row!.Status == "Pending", "proposal_not_pending", "The proposal was already decided.", 409);
        Rules.Version(row.Version, reference.ExpectedProposalVersion);
        Rules.Require(allowExpired || row.ExpiresAt > time.GetUtcNow(), "proposal_expired", "The proposal expired. Ask for a new one.", 409);
        Rules.Require(CryptographicOperations.FixedTimeEquals(Convert.FromHexString(row.PayloadHash), Convert.FromHexString(Hash(row.Action, row.Payload))),
            "proposal_tampered", "The proposal content no longer matches its fingerprint.", 409);
        return row;
    }

    private async Task CompleteAsync(AiProposal row, Guid resultId, CancellationToken ct)
    {
        row.Status = "Executed"; row.ResultId = resultId; row.DecidedAt = time.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }

    private static string Hash(string action, string payload) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(action + "\n" + payload)));
}
