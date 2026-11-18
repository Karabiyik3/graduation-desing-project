namespace YusufErp.Contracts.Erp;

public sealed record FinanceSummary(int InvoiceCount, decimal InvoicedTotal, int PaymentCount);
public sealed record EnergyScope(DateTimeOffset From, DateTimeOffset To, Guid? ProductionOrderId, Guid? WarehouseId, Guid? LegId);
public sealed record ProposalReference(Guid ProposalId, long ExpectedProposalVersion);

/// <summary>Fixed in-process ERP adapters. The calling host supplies the authenticated request context.</summary>
public interface IErpTools
{
    Task<ToolResult<PageDto<StockDto>>> GetAvailabilityAsync(Guid? productId, Guid? warehouseId, int page, int pageSize, CancellationToken ct);
    Task<ToolResult<MaterialRequirement[]>> GetMaterialRequirementsAsync(Guid recipeId, Guid warehouseId, decimal quantity, CancellationToken ct);
    Task<ToolResult<FinanceSummary>> GetFinancialSummaryAsync(CancellationToken ct);
    Task<ToolResult<LeaveContext>> GetOwnLeaveContextAsync(int year, CancellationToken ct);
    Task<ToolResult<IndicatorDto[]>> GetEnergyIndicatorsAsync(EnergyScope scope, CancellationToken ct);
    Task<OrderDto> CreatePurchaseDraftAsync(ProposalReference proposal, CancellationToken ct);
    Task<LeaveDto> RequestOwnLeaveAsync(ProposalReference proposal, CancellationToken ct);
}
