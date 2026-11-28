namespace Erp.Contracts.Erp;

// B15: document attachments (kept in PostgreSQL) and AI purchase-draft proposals read from a supplier document.

public sealed record AttachmentInput(string OwnerType, Guid OwnerId, string FileName, string ContentBase64);

public sealed record AttachmentDto(Guid Id, string OwnerType, Guid OwnerId, string FileName, string ContentType, int FileSize, string ExtractionStatus, DateTimeOffset CreatedAt);

public sealed record DocumentProposalInput(string FileName, string ContentBase64);

public sealed record ExtractedLine(string? ProductCode, string? ProductName, decimal? Quantity, decimal? UnitPrice, decimal? TaxRate, Guid? ProductId, string? Problem);

public sealed record DocumentProposalDto(ProposalDto? Proposal, AttachmentDto? Attachment, string? DocumentNumber, string? SupplierText, string? SupplierCode,
    ExtractedLine[] Lines, string[] Warnings, string ModelId);
