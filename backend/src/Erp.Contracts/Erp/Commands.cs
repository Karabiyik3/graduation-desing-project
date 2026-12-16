namespace Erp.Contracts.Erp;

public sealed record Command<T>(Guid RequestId, T Data);
public sealed record EntityResult(Guid Id, long Version = 1);
public sealed record VersionInput(long ExpectedVersion);
public sealed record DecisionInput(long ExpectedVersion, bool Approve, string Reason);
public sealed record ProductInput(Guid? Id, long? ExpectedVersion, string Code, string Name, string Unit, decimal ReorderLevel, bool Active = true, decimal SalePrice = 0);
public sealed record WarehouseInput(Guid? Id, long? ExpectedVersion, string Code, string Name, bool Active = true, string? City = null);
public sealed record PartnerInput(Guid? Id, long? ExpectedVersion, string Kind, string Code, string Name, string Contact, bool Active = true,
    string? TaxNumber = null, string? City = null, int PaymentTermDays = 30);
public sealed record UserInput(Guid AuthSubject, string DisplayName, string[] Roles);
public sealed record RolesInput(long ExpectedVersion, bool Active, string[] Roles);
public sealed record LoginInput(string Email, string Password);
public sealed record TokenResult(string AccessToken, long ExpiresIn, string TokenType);
public sealed record ActorDto(Guid Id, string DisplayName, long Version, string[] Roles, string[] Permissions, Guid? EmployeeId);
public sealed record ProductDto(Guid Id, string Code, string Name, string Unit, decimal ReorderLevel, bool Active, long Version, decimal SalePrice = 0);
public sealed record WarehouseDto(Guid Id, string Code, string Name, bool Active, long Version, string? City = null);
public sealed record PartnerDto(Guid Id, string Kind, string Code, string Name, bool Active, long Version, string? TaxNumber = null, string? City = null, int PaymentTermDays = 30);
public sealed record StockItem(Guid ProductId, decimal Quantity, decimal UnitCost = 0);
public sealed record MovementInput(string Kind, Guid WarehouseId, Guid? TargetWarehouseId, StockItem[] Lines, string Reason);
public sealed record MovementResult(Guid Id, decimal TotalValue, Guid? JournalId);
public sealed record StockDto(Guid ProductId, Guid WarehouseId, decimal Quantity, decimal InventoryValue, decimal? AverageCost, bool BelowReorderLevel, long Version);
public sealed record OrderItem(Guid ProductId, decimal Quantity, decimal UnitPrice, decimal DemoTaxRate);
public sealed record OrderInput(Guid? Id, long? ExpectedVersion, string Number, string Kind, Guid PartnerId, OrderItem[] Lines, Guid? WarehouseId = null, string? Note = null, bool Quote = false);
public sealed record OrderDto(Guid Id, string Number, string Kind, Guid PartnerId, string Status, decimal Net, decimal Tax, long Version, DateTimeOffset? CreatedAt = null,
    Guid? WarehouseId = null, string? Note = null);
public sealed record OrderLineDto(Guid Id, Guid ProductId, decimal Quantity, decimal UnitPrice, decimal DemoTaxRate, decimal Fulfilled);
public sealed record OrderDetail(OrderDto Order, OrderLineDto[] Lines);
public sealed record FulfilmentItem(Guid OrderLineId, decimal Quantity);
public sealed record FulfilmentInput(long ExpectedVersion, Guid WarehouseId, FulfilmentItem[] Lines);
public sealed record ReturnItem(Guid OrderLineId, decimal Quantity);
/// <summary>Return of delivered or received goods that are not yet invoiced. A purchase return names the receipt it reverses.</summary>
public sealed record ReturnInput(long ExpectedVersion, Guid WarehouseId, Guid? ReceiptId, ReturnItem[] Lines, string Reason);
public sealed record ReturnResult(Guid Id, Guid MovementId, Guid JournalId, long OrderVersion);
public sealed record FulfilmentResult(Guid Id, Guid MovementId, Guid JournalId, long OrderVersion);
public sealed record JournalSummary(Guid Id, string Reference, string SourceType, Guid SourceId,
    DateTimeOffset PostedAt, string Reason, Guid? ReversalOf, Guid? ReversedBy, decimal Debit, decimal Credit);
public sealed record JournalPostingLine(Guid Id, Guid AccountId, string AccountCode, string AccountName, decimal Debit, decimal Credit);
public sealed record JournalDetail(JournalSummary Journal, JournalPostingLine[] Lines);
public sealed record JournalItem(Guid AccountId, decimal Debit, decimal Credit);
public sealed record JournalInput(string Reference, JournalItem[] Lines, string Reason);
public sealed record ReversalInput(string Reason);
public sealed record InvoiceInput(string Number, string Kind, Guid PartnerId, Guid? OrderId, Guid? ReceiptId, long? ExpectedSourceVersion, OrderItem[] Lines);
public sealed record InvoiceResult(Guid Id, Guid JournalId, decimal Net, decimal Tax, decimal Total, decimal Outstanding);
public sealed record PaymentAllocation(Guid InvoiceId, decimal Amount);
public sealed record PaymentInput(Guid PartnerId, Guid CashAccountId, decimal Amount, PaymentAllocation[] Allocations);
public sealed record PaymentResult(Guid Id, Guid JournalId, decimal Amount, decimal Allocated, decimal Unallocated);
public sealed record AccountDto(Guid Id, string Code, string Name, string Kind);
public sealed record RecipeItem(Guid ProductId, decimal QuantityPerUnit);
public sealed record RecipeInput(Guid ProductId, string Version, decimal LaborPerUnit, decimal OverheadPerUnit, RecipeItem[] Components);
public sealed record PlanInput(string Number, Guid RecipeId, Guid WarehouseId, decimal Quantity);
public sealed record MaterialRequirement(Guid ProductId, decimal Required, decimal Available, decimal Shortage, decimal? PlannedCost = null);
public sealed record PlanResult(Guid Id, long Version, MaterialRequirement[] Requirements);
public sealed record ConsumptionInput(Guid ProductId, decimal Quantity);
public sealed record CompletionInput(long ExpectedVersion, decimal Accepted, decimal Rejected, ConsumptionInput[] Consumption);
public sealed record CompletionResult(Guid Id, Guid MovementId, Guid JournalId, decimal TotalCost, decimal CostPerAcceptedUnit, long Version);
public sealed record EmployeeInput(Guid? Id, long? ExpectedVersion, string Code, Guid? UserId, string Name, decimal DemoBaseSalary, decimal LeaveAllowance, bool Active = true,
    string? Department = null, string? Title = null, DateOnly? HireDate = null);
public sealed record EmployeeDto(Guid Id, string Code, Guid? UserId, string Name, decimal DemoBaseSalary, decimal LeaveAllowance, bool Active, long Version,
    string? Department = null, string? Title = null, DateOnly? HireDate = null);
public sealed record LeaveInput(DateOnly StartDate, DateOnly EndDate, string Category);
public sealed record LeaveContext(Guid EmployeeId, decimal Allowance, decimal ApprovedDays, decimal Remaining, int Year);
public sealed record LeaveDto(Guid Id, Guid EmployeeId, DateOnly StartDate, DateOnly EndDate, decimal WorkingDays, string Category, string Status, long Version);
public sealed record TimeInput(Guid? Id, long? ExpectedVersion, Guid EmployeeId, DateOnly Day, string Kind, decimal Hours, decimal OvertimeRate, bool Reviewed);
public sealed record PayrollInput(Guid EmployeeId, long ExpectedEmployeeVersion, string Period, decimal DemoDeductions);
public sealed record PayrollResult(Guid Id, int Revision, decimal Base, decimal Overtime, decimal DemoDeductions, decimal Gross, decimal Net, string Label);
public sealed record EnergyTarget(Guid? ProductionOrderId, Guid? WarehouseId, Guid? LegId, decimal Quantity, string Basis);
public sealed record ObservationInput(string Carrier, string Unit, DateTimeOffset StartAt, DateTimeOffset EndAt, string EvidenceStatus, decimal? Quantity, decimal? OpeningReading, decimal? ClosingReading, string SourceKey, string SourceMetadata, Guid? SupersedesId, long? ExpectedSourceVersion, Guid? FactorId, EnergyTarget[] Allocations);
public sealed record FactorInput(string Carrier, string FromUnit, string ToUnit, decimal Factor, string Source, string Version, DateOnly ValidFrom, DateOnly? ValidTo);
public sealed record TransportShareInput(Guid? DeliveryId, Guid? ReceiptId, Guid? MovementId, decimal Share, string Basis, decimal? TransportedUnits, string? Unit);
public sealed record TransportInput(string Reference, string Mode, DateTimeOffset StartAt, DateTimeOffset EndAt, decimal? DistanceKm, decimal? RateLPer100Km, decimal? ActualFuelLitres, string SourceMetadata, TransportShareInput[] Shares);
public sealed record TransportResult(Guid Id, Guid ObservationId, decimal? FuelLitres, string EvidenceStatus);
public sealed record IndicatorDto(string Carrier, string Unit, decimal? Quantity, decimal? PerUnit, string? OutputUnit, int KnownSources, int UnknownSources, string? UnavailableReason,
    Guid[]? SourceIds = null, bool SourcesTruncated = false, DateTimeOffset? QueriedAtUtc = null, int MissingFactorSources = 0);
public sealed record KeywordRule(string Keyword, string[] Synonyms, int Weight, bool Required);
public sealed record JobPostingInput(Guid? Id, long? ExpectedVersion, string Title, string Description, string Status, decimal MinScore, KeywordRule[] Keywords);
public sealed record JobPostingDto(Guid Id, string Title, string Description, string Status, decimal MinScore, KeywordRule[] Keywords, long Version, DateTimeOffset CreatedAt, int Applications = 0);
/// <summary>A CV upload. The file travels as base64 inside the normal command envelope (at most 2 MB decoded).</summary>
public sealed record ApplicationInput(string CandidateName, string? Email, string FileName, string ContentBase64);
public sealed record ApplicationDto(Guid Id, Guid PostingId, string CandidateName, string? Email, string FileName, int FileSize, string ExtractionStatus, string Status, decimal? Score, long Version, DateTimeOffset CreatedAt,
    string? Band = null, string? Recommendation = null, string? DecisionNote = null,
    DateTimeOffset? InterviewStart = null, DateTimeOffset? InterviewEnd = null, string? InterviewLocation = null, string? MeetingUrl = null);
public sealed record KeywordMatch(string Keyword, string Term, int Weight, bool Required, string Snippet);
/// <summary>Keyword screening outcome. Recommendation is advice only: EliminationCandidate never changes the application status by itself.</summary>
public sealed record ScreeningDto(decimal? Score, string Band, string Recommendation, KeywordMatch[] Matched, string[] Missing, string[] Flags, string RuleVersion, DateTimeOffset ComputedAt);
public sealed record ApplicationDetail(ApplicationDto Application, string CvText, ScreeningDto? Screening = null);
public sealed record ApplicationDecisionInput(long ExpectedVersion, string Status, string? Note);
/// <summary>Interview slot. With CreateMeet the server asks Google Calendar for a Meet link and Google invites the candidate.</summary>
public sealed record InterviewInput(long ExpectedVersion, DateTimeOffset Start, int DurationMinutes, string? Location, bool CreateMeet, bool EmailCandidate);
public sealed record BulkDecisionItem(Guid ApplicationId, long ExpectedVersion);
public sealed record BulkDecisionInput(BulkDecisionItem[] Items, string Status, string? Note);
public sealed record PageDto<T>(T[] Items, int Page, int PageSize, long Total, DateTimeOffset QueriedAtUtc)
{
    public long TotalCount => Total;
}
public sealed record ToolResult<T>(T Data, DateTimeOffset QueriedAtUtc, string Calculation, string[]? Sources = null);
