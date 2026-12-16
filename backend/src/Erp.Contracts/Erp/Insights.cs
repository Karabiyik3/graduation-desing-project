namespace Erp.Contracts.Erp;

// B16/B17: deterministic forecasts, anomaly rules and audit reads. AI may explain these figures but never computes them.

public sealed record StockForecastRow(Guid ProductId, string ProductCode, string ProductName, Guid WarehouseId, string WarehouseCode,
    decimal OnHand, decimal ReorderLevel, decimal AverageDailyUse, decimal? DaysOfCover, DateOnly? ProjectedStockout, string Status,
    decimal SuggestedQuantity, Guid? SupplierId, string? SupplierCode, decimal? LastUnitPrice);

public sealed record StockForecastDto(DateTimeOffset AsOfUtc, int WindowDays, int CoverTargetDays, string Method, StockForecastRow[] Rows);

public sealed record CashFlowBucket(int Days, decimal Receivables, decimal Payables, decimal Net, decimal ProjectedBalance, int ReceivableCount, int PayableCount);

public sealed record CashFlowDto(DateTimeOffset AsOfUtc, decimal OpeningCash, decimal OverdueReceivables, decimal OverduePayables,
    decimal LaterReceivables, decimal LaterPayables, string Method, CashFlowBucket[] Buckets);

public sealed record AnomalyDto(string Kind, string Severity, string Title, string Detail, string SourceType, Guid SourceId, string Rule, DateTimeOffset OccurredAtUtc);

public sealed record AuditQuery(string? Operation, string? Outcome, int Days, int Limit);

public sealed record AuditEventDto(DateTimeOffset OccurredAtUtc, string Actor, string Operation, string TargetType, Guid? TargetId, string Outcome);
