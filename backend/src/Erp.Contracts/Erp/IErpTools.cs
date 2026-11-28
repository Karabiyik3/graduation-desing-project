namespace Erp.Contracts.Erp;

public sealed record FinanceSummary(int InvoiceCount, decimal InvoicedTotal, int PaymentCount);
public sealed record EnergyScope(DateTimeOffset From, DateTimeOffset To, Guid? ProductionOrderId, Guid? WarehouseId, Guid? LegId);
public sealed record ProposalReference(Guid ProposalId, long ExpectedProposalVersion);
/// <summary>AI-supplied purchase draft content. Actor, number and status are always decided by the server.</summary>
public sealed record PurchaseDraftProposalInput(Guid PartnerId, OrderItem[] Lines);
public sealed record ProposalDto(Guid Id, string Action, string Status, string Payload, DateTimeOffset ExpiresAt, long Version, Guid? ResultId, DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt);

/// <summary>Fixed in-process ERP adapters. The calling host supplies the authenticated request context.</summary>
public interface IErpTools
{
    Task<ToolResult<PageDto<StockDto>>> GetAvailabilityAsync(Guid? productId, Guid? warehouseId, int page, int pageSize, CancellationToken ct);
    Task<ToolResult<MaterialRequirement[]>> GetMaterialRequirementsAsync(Guid recipeId, Guid warehouseId, decimal quantity, CancellationToken ct);
    Task<ToolResult<FinanceSummary>> GetFinancialSummaryAsync(CancellationToken ct);
    Task<ToolResult<LeaveContext>> GetOwnLeaveContextAsync(int year, CancellationToken ct);
    Task<ToolResult<IndicatorDto[]>> GetEnergyIndicatorsAsync(EnergyScope scope, CancellationToken ct);
    Task<ToolResult<StockForecastDto>> GetStockForecastAsync(int windowDays, CancellationToken ct);
    Task<ToolResult<CashFlowDto>> GetCashFlowForecastAsync(CancellationToken ct);
    Task<ToolResult<AnomalyDto[]>> GetAnomaliesAsync(Guid? sourceId, CancellationToken ct);
    Task<ToolResult<AuditEventDto[]>> GetAuditEventsAsync(AuditQuery query, CancellationToken ct);
    /// <summary>Stores a pending proposal for the current actor. It has no business effect until the owner confirms it.</summary>
    Task<ProposalDto> ProposePurchaseDraftAsync(Command<PurchaseDraftProposalInput> command, CancellationToken ct);
    Task<ProposalDto> ProposeOwnLeaveAsync(Command<LeaveInput> command, CancellationToken ct);
    /// <summary>Executes an owner-confirmed proposal through the normal ERP service in one transaction.</summary>
    Task<OrderDto> CreatePurchaseDraftAsync(ProposalReference proposal, CancellationToken ct);
    Task<LeaveDto> RequestOwnLeaveAsync(ProposalReference proposal, CancellationToken ct);
    Task<ProposalDto> RejectProposalAsync(ProposalReference proposal, CancellationToken ct);
}
