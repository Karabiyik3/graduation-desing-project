using Microsoft.EntityFrameworkCore;
using YusufErp.Api.Domain;
using YusufErp.Api.Identity;
using YusufErp.Api.Modules;
using YusufErp.Api.Persistence;
using YusufErp.Contracts.Erp;

namespace YusufErp.Api.Platform;

public sealed class ErpTools(ActorAccess access, ReportService reports, ProductionService production, HumanResourcesService hr, ErpDbContext db, TimeProvider time) : IErpTools
{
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
    // S09 proposal storage/ownership/expiry/source-version verification must join the same transaction.
    // No client/model boolean can activate these methods while that shared contract is unresolved.
    public Task<OrderDto> CreatePurchaseDraftAsync(ProposalReference proposal, CancellationToken ct) => Task.FromException<OrderDto>(PendingConfirmation());
    public Task<LeaveDto> RequestOwnLeaveAsync(ProposalReference proposal, CancellationToken ct) => Task.FromException<LeaveDto>(PendingConfirmation());
    private static DomainException PendingConfirmation() => new(503, "ai_confirmation_contract_pending", "S09 server-verified proposal confirmation and shared transaction integration are pending.");
}
