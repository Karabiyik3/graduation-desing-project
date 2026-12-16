namespace Erp.Api.Persistence;

public abstract class Entity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? CreatedBy { get; set; }
}

public sealed class AppUser : Entity
{
    public string DisplayName { get; set; } = "";
    public bool Active { get; set; }
}

public sealed class Role : Entity
{
    public string Name { get; set; } = "";
}

public sealed class Permission : Entity
{
    public string Code { get; set; } = "";
}

public sealed class UserRole
{
    public Guid UserId { get; set; }
    public Guid RoleId { get; set; }
}

public sealed class RolePermission
{
    public Guid RoleId { get; set; }
    public Guid PermissionId { get; set; }
}

public sealed class Partner : Entity
{
    public string Code { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string Contact { get; set; } = "{}";
    public bool Active { get; set; }
    public string? TaxNumber { get; set; }
    public string? City { get; set; }
    public int PaymentTermDays { get; set; } = 30;
    /// <summary>Maximum open receivable plus uninvoiced confirmed orders, in TRY. Zero means no limit.</summary>
    public decimal CreditLimit { get; set; }
    /// <summary>Default sales discount for this customer (0 to 0.5).</summary>
    public decimal DiscountRate { get; set; }
}

public sealed class Product : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal ReorderLevel { get; set; }
    public bool Active { get; set; }
    public decimal SalePrice { get; set; }
    /// <summary>Shelf or bin inside the warehouse, shown on picking lists.</summary>
    public string? BinLocation { get; set; }
    /// <summary>Unit the supplier sells in (for example a box) and how many stock units it holds.</summary>
    public string? PurchaseUnit { get; set; }
    public decimal PurchaseFactor { get; set; } = 1;
}

public sealed class Warehouse : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Active { get; set; }
    public string? City { get; set; }
}

public sealed class OrderRecord : Entity
{
    public string Number { get; set; } = "";
    public string Kind { get; set; } = "";
    public Guid PartnerId { get; set; }
    public string Status { get; set; } = "";
    public decimal Net { get; set; }
    public decimal Tax { get; set; }
    public Guid? WarehouseId { get; set; }
    public string? Note { get; set; }
    /// <summary>Last day a sales quote can be confirmed.</summary>
    public DateOnly? ValidUntil { get; set; }
    public string? CancelReason { get; set; }
    /// <summary>Currency the partner quoted in. Line prices are stored in TRY at this fixed rate.</summary>
    public string Currency { get; set; } = "TRY";
    public decimal ExchangeRate { get; set; } = 1;
}

public sealed class OrderLine : Entity
{
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DemoTaxRate { get; set; }
}

public sealed class PurchaseDecision : Entity
{
    public Guid OrderId { get; set; }
    public Guid ActorId { get; set; }
    public string Decision { get; set; } = "";
    public string Reason { get; set; } = "";
    public long OrderVersion { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
}

public sealed class Delivery : Entity
{
    public Guid OrderId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid MovementId { get; set; }
    public Guid JournalId { get; set; }
    public Guid RequestId { get; set; }
}

public sealed class DeliveryLine : Entity
{
    public Guid DeliveryId { get; set; }
    public Guid OrderLineId { get; set; }
    public decimal Quantity { get; set; }
    public string? Lot { get; set; }
}

public sealed class Receipt : Entity
{
    public Guid OrderId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid MovementId { get; set; }
    public Guid JournalId { get; set; }
    public Guid RequestId { get; set; }
}

public sealed class ReceiptLine : Entity
{
    public Guid ReceiptId { get; set; }
    public Guid OrderLineId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public string? Lot { get; set; }
}

public sealed class OrderReturn : Entity
{
    public Guid OrderId { get; set; }
    public string Kind { get; set; } = "";
    public Guid? ReceiptId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid MovementId { get; set; }
    public Guid JournalId { get; set; }
    public Guid RequestId { get; set; }
    public string Reason { get; set; } = "";
}

public sealed class OrderReturnLine : Entity
{
    public Guid ReturnId { get; set; }
    public Guid OrderLineId { get; set; }
    public Guid? ReceiptId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
}

public sealed class StockMovement : Entity
{
    public string Kind { get; set; } = "";
    public string SourceType { get; set; } = "";
    public Guid SourceId { get; set; }
    public Guid? ReversalOf { get; set; }
    public DateTimeOffset PostedAt { get; set; }
    public Guid RequestId { get; set; }
    public string Reason { get; set; } = "";
}

public sealed class StockLine : Entity
{
    public Guid MovementId { get; set; }
    public Guid ProductId { get; set; }
    public Guid WarehouseId { get; set; }
    public decimal SignedQuantity { get; set; }
    public decimal SignedValue { get; set; }
}

public sealed class StockBalance
{
    public Guid ProductId { get; set; }
    public Guid WarehouseId { get; set; }
    public decimal Quantity { get; set; }
    public decimal InventoryValue { get; set; }
    public long Version { get; set; } = 1;
}

public sealed class Account : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public bool Active { get; set; }
}

public sealed class Journal : Entity
{
    public string Reference { get; set; } = "";
    public string SourceType { get; set; } = "";
    public Guid SourceId { get; set; }
    public Guid? ReversalOf { get; set; }
    public DateTimeOffset PostedAt { get; set; }
    public Guid RequestId { get; set; }
    public string Reason { get; set; } = "";
}

public sealed class JournalLine : Entity
{
    public Guid JournalId { get; set; }
    public Guid AccountId { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? CostCenter { get; set; }
}

public sealed class Invoice : Entity
{
    public string Number { get; set; } = "";
    public Guid PartnerId { get; set; }
    public string Kind { get; set; } = "";
    public Guid? OrderId { get; set; }
    public Guid? ReceiptId { get; set; }
    public Guid JournalId { get; set; }
    public decimal Total { get; set; }
    public string Status { get; set; } = "";
    public DateOnly? DueDate { get; set; }
}

public sealed class InvoiceLine : Entity
{
    public Guid InvoiceId { get; set; }
    public Guid ProductId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DemoTaxRate { get; set; }
    public decimal Net { get; set; }
    public decimal Tax { get; set; }
}

/// <summary>Credit note against a posted sales invoice. It reduces the invoice balance; goods can come back to stock at their issue cost.</summary>
public sealed class CreditNote : Entity
{
    public string Number { get; set; } = "";
    public Guid InvoiceId { get; set; }
    public Guid PartnerId { get; set; }
    public string Reason { get; set; } = "";
    public decimal Net { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    public Guid JournalId { get; set; }
    public Guid? MovementId { get; set; }
    public Guid? WarehouseId { get; set; }
    public Guid RequestId { get; set; }
}

public sealed class CreditNoteLine : Entity
{
    public Guid CreditNoteId { get; set; }
    public Guid ProductId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DemoTaxRate { get; set; }
    public decimal Net { get; set; }
    public decimal Tax { get; set; }
    public decimal UnitCost { get; set; }
}

public sealed class Payment : Entity
{
    public Guid PartnerId { get; set; }
    public Guid CashAccountId { get; set; }
    public decimal Amount { get; set; }
    public Guid JournalId { get; set; }
    public Guid RequestId { get; set; }
}

public sealed class Allocation : Entity
{
    public Guid PaymentId { get; set; }
    public Guid InvoiceId { get; set; }
    public decimal Amount { get; set; }
}

public sealed class Recipe : Entity
{
    public Guid ProductId { get; set; }
    public string RecipeVersion { get; set; } = "";
    public decimal LaborPerUnit { get; set; }
    public decimal OverheadPerUnit { get; set; }
    public bool Active { get; set; }
}

public sealed class RecipeComponent : Entity
{
    public Guid BomId { get; set; }
    public Guid ComponentId { get; set; }
    public decimal QuantityPerUnit { get; set; }
}

public sealed class ProductionOrder : Entity
{
    public string Number { get; set; } = "";
    public Guid BomId { get; set; }
    public Guid WarehouseId { get; set; }
    public decimal Planned { get; set; }
    public decimal Accepted { get; set; }
    public decimal Rejected { get; set; }
    public string Status { get; set; } = "";
    public decimal TotalCost { get; set; }
    public Guid? MovementId { get; set; }
    public Guid? JournalId { get; set; }
    public string? RejectReason { get; set; }
    public Guid? WorkCenterId { get; set; }
    public DateOnly? PlannedStart { get; set; }
    public decimal PlannedHours { get; set; }
}

public sealed class WorkCenter : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal HoursPerDay { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>Quality check of a finished batch or a goods receipt. Posted once, never edited.</summary>
public sealed class QualityInspection : Entity
{
    public Guid? ProductionOrderId { get; set; }
    public Guid? ReceiptId { get; set; }
    public string Result { get; set; } = "";
    public string? Note { get; set; }
}

/// <summary>Internal request for goods; purchasing turns it into a draft purchase order.</summary>
public sealed class PurchaseRequest : Entity
{
    public string Number { get; set; } = "";
    public Guid ProductId { get; set; }
    public decimal Quantity { get; set; }
    public string Reason { get; set; } = "";
    public string Status { get; set; } = "Open";
    public Guid? OrderId { get; set; }
    public string? DecisionNote { get; set; }
}

public sealed class Budget : Entity
{
    public Guid AccountId { get; set; }
    /// <summary>Month as yyyy-MM.</summary>
    public string Period { get; set; } = "";
    public decimal Amount { get; set; }
}

/// <summary>File attached to an invoice, order or employee (at most 2 MB). Removing only deactivates it.</summary>
public sealed class FileAttachment : Entity
{
    public string TargetType { get; set; } = "";
    public Guid TargetId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public int FileSize { get; set; }
    public byte[] Content { get; set; } = [];
    public bool Active { get; set; } = true;
}

public sealed class ProductionConsumption : Entity
{
    public Guid ProductionOrderId { get; set; }
    public Guid ProductId { get; set; }
    public decimal PlannedQuantity { get; set; }
    public decimal ActualQuantity { get; set; }
    public Guid MovementLineId { get; set; }
}

public sealed class Employee : Entity
{
    public string Code { get; set; } = "";
    public Guid? UserId { get; set; }
    public string Name { get; set; } = "";
    public decimal DemoBaseSalary { get; set; }
    public decimal LeaveAllowance { get; set; }
    public bool Active { get; set; }
    public string? Department { get; set; }
    public string? Title { get; set; }
    public DateOnly? HireDate { get; set; }
}

public sealed class LeaveRequest : Entity
{
    public Guid EmployeeId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public decimal WorkingDays { get; set; }
    public string Category { get; set; } = "";
    public string Status { get; set; } = "";
}

public sealed class LeaveDecision : Entity
{
    public Guid LeaveRequestId { get; set; }
    public Guid ActorId { get; set; }
    public string Decision { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTimeOffset DecidedAt { get; set; }
}

public sealed class TimeEntry : Entity
{
    public Guid EmployeeId { get; set; }
    public DateOnly Day { get; set; }
    public string Kind { get; set; } = "";
    public decimal Hours { get; set; }
    public bool Reviewed { get; set; }
    public decimal OvertimeRate { get; set; }
}

public sealed class PayrollDraft : Entity
{
    public Guid EmployeeId { get; set; }
    public string Period { get; set; } = "";
    public int Revision { get; set; }
    public decimal Base { get; set; }
    public decimal Overtime { get; set; }
    public decimal DemoDeductions { get; set; }
    public decimal Gross { get; set; }
    public string SourceSnapshot { get; set; } = "{}";
}

public sealed class TransportLeg : Entity
{
    public string Reference { get; set; } = "";
    public string Mode { get; set; } = "";
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    public decimal? DistanceKm { get; set; }
    public decimal? RateLitresPer100Km { get; set; }
    public string SourceMetadata { get; set; } = "{}";
}

public sealed class TransportShare : Entity
{
    public Guid LegId { get; set; }
    public Guid? DeliveryId { get; set; }
    public Guid? ReceiptId { get; set; }
    public Guid? MovementId { get; set; }
    public decimal Share { get; set; }
    public string Basis { get; set; } = "";
    public decimal? TransportedUnits { get; set; }
    public string? Unit { get; set; }
}

public sealed class EnergyFactor : Entity
{
    public string Carrier { get; set; } = "";
    public string FromUnit { get; set; } = "";
    public string ToUnit { get; set; } = "";
    public decimal Factor { get; set; }
    public string Source { get; set; } = "";
    public string FactorVersion { get; set; } = "";
    public DateOnly ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
}

public sealed class EnergyObservation : Entity
{
    public string Carrier { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal? Quantity { get; set; }
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    public string EvidenceStatus { get; set; } = "";
    public string SourceKey { get; set; } = "";
    public string SourceMetadata { get; set; } = "{}";
    public Guid? FactorId { get; set; }
    public Guid? SupersedesId { get; set; }
}

public sealed class EnergyAllocation : Entity
{
    public Guid ObservationId { get; set; }
    public Guid? ProductionOrderId { get; set; }
    public Guid? WarehouseId { get; set; }
    public Guid? LegId { get; set; }
    public decimal Quantity { get; set; }
    public string Basis { get; set; } = "";
}

public sealed class AiProposal : Entity
{
    public Guid OwnerId { get; set; }
    public string Action { get; set; } = "";
    public string Payload { get; set; } = "{}";
    public string PayloadHash { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public DateTimeOffset ExpiresAt { get; set; }
    public Guid? ResultId { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
}

public sealed class JobPosting : Entity
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Status { get; set; } = "Draft";
    public decimal MinScore { get; set; }
    public string Keywords { get; set; } = "[]";
}

public sealed class JobApplication : Entity
{
    public Guid PostingId { get; set; }
    public string CandidateName { get; set; } = "";
    public string? Email { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public int FileSize { get; set; }
    public string FileHash { get; set; } = "";
    public string CvText { get; set; } = "";
    public string ExtractionStatus { get; set; } = "";
    public string Status { get; set; } = "New";
    public decimal? Score { get; set; }
    public string? Band { get; set; }
    public string? Recommendation { get; set; }
    public string? DecisionNote { get; set; }
    public DateTimeOffset? InterviewStart { get; set; }
    public DateTimeOffset? InterviewEnd { get; set; }
    public string? InterviewLocation { get; set; }
    public string? MeetingUrl { get; set; }
    public int? InterviewScore { get; set; }
    public string? InterviewNote { get; set; }
    /// <summary>B20c: set when the retention job removed the CV text, file and contact details.</summary>
    public DateTimeOffset? AnonymizedAt { get; set; }
}

public sealed class ScreeningResult : Entity
{
    public Guid ApplicationId { get; set; }
    public long PostingVersion { get; set; }
    public string RuleVersion { get; set; } = "";
    public decimal? Score { get; set; }
    public string Band { get; set; } = "";
    public string Recommendation { get; set; } = "";
    public string Details { get; set; } = "{}";
    public DateTimeOffset ComputedAt { get; set; }
}

/// <summary>B20c: immutable AI similarity between a CV and a posting version; separate from the rule score.</summary>
public sealed class ApplicationAiScore : Entity
{
    public Guid ApplicationId { get; set; }
    public long PostingVersion { get; set; }
    public string ModelId { get; set; } = "";
    public decimal Similarity { get; set; }
    public DateTimeOffset ComputedAt { get; set; }
}

/// <summary>B15: immutable file attached to a purchase order, invoice or AI proposal; bytes stay in PostgreSQL.</summary>
public sealed class DocumentAttachment : Entity
{
    public string OwnerType { get; set; } = "";
    public Guid OwnerId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public int FileSize { get; set; }
    public string FileHash { get; set; } = "";
    public string ExtractedText { get; set; } = "";
    public string ExtractionStatus { get; set; } = "";
    public byte[] Content { get; set; } = [];
}

public sealed class ApplicationFile : Entity
{
    public Guid ApplicationId { get; set; }
    public byte[] Content { get; set; } = [];
}

/// <summary>Message to send after the business transaction commits (transactional outbox).</summary>
public sealed class OutboxMessage : Entity
{
    public string Channel { get; set; } = "Email";
    public string Topic { get; set; } = "";
    public Guid? RecipientUserId { get; set; }
    public string? RecipientCapability { get; set; }
    public string? RecipientEmail { get; set; }
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public string? Link { get; set; }
    public string? AttachmentName { get; set; }
    public string? Attachment { get; set; }
    public string Status { get; set; } = "Pending";
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public string? LastError { get; set; }
}

public sealed class CommandRequest
{
    public Guid ActorId { get; set; }
    public string Operation { get; set; } = "";
    public Guid RequestId { get; set; }
    public string PayloadHash { get; set; } = "";
    public string ResultReference { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AuditEvent : Entity
{
    public Guid? ActorId { get; set; }
    public string Operation { get; set; } = "";
    public string TargetType { get; set; } = "";
    public Guid? TargetId { get; set; }
    public Guid? RequestId { get; set; }
    public string Outcome { get; set; } = "";
    public DateTimeOffset OccurredAt { get; set; }
    public string RedactedMetadata { get; set; } = "{}";
}
