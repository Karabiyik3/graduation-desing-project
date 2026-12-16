using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Identity;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Modules;

/// <summary>
/// B15 document attachments. Files are immutable rows in PostgreSQL (no Storage service). Access follows the owner:
/// purchase order or invoice readers, or only the owner of an AI proposal. A confirmed proposal's document is also
/// shown with the purchase order it produced.
/// </summary>
public sealed class AttachmentService(ErpDbContext db, CvTextExtractor extractor, TimeProvider time)
{
    public static readonly string[] OwnerTypes = ["PurchaseOrder", "Invoice"];
    private static readonly string[] OrderWriters = [Capabilities.Purchase, Capabilities.PurchaseDraft, Capabilities.Receive];
    private static readonly string[] OrderReaders = [.. OrderWriters, Capabilities.Approve, Capabilities.CommercialSummary, Capabilities.FinanceRead];
    private static readonly string[] InvoiceWriters = [Capabilities.Finance];
    private static readonly string[] InvoiceReaders = [Capabilities.Finance, Capabilities.FinanceRead, Capabilities.FinanceSummary];
    public static readonly string[] AnyWriter = [.. OrderWriters, .. InvoiceWriters];

    public async Task<AttachmentDto> AddAsync(AttachmentInput input, ActorDto actor, CancellationToken ct)
    {
        Rules.Require(OwnerTypes.Contains(input.OwnerType), "invalid_owner_type", "Attach files to a purchase order or an invoice.");
        Require(actor, input.OwnerType == "Invoice" ? InvoiceWriters : OrderWriters);
        await RequireOwnerAsync(input.OwnerType, input.OwnerId, ct);
        // The command executor already audits this write.
        return await StoreAsync(input.OwnerType, input.OwnerId, input.FileName, Decode(input.ContentBase64), actor, ct, audit: false);
    }

    /// <summary>Validates and stores a file; callers have already authorised the owner.</summary>
    public async Task<AttachmentDto> StoreAsync(string ownerType, Guid ownerId, string fileName, byte[] content, ActorDto actor, CancellationToken ct, bool audit = true)
    {
        var (name, contentType, text, readable) = Read(fileName, content);
        var row = new DocumentAttachment
        {
            OwnerType = ownerType, OwnerId = ownerId, FileName = name, ContentType = contentType, FileSize = content.Length,
            FileHash = Convert.ToHexString(SHA256.HashData(content)), ExtractedText = text, ExtractionStatus = readable ? "Extracted" : "Unreadable",
            Content = content, CreatedBy = actor.Id,
        };
        db.Add(row);
        if (audit)
            db.Add(new AuditEvent { ActorId = actor.Id, Operation = "AttachDocument", TargetType = ownerType, TargetId = ownerId, Outcome = "Succeeded",
                OccurredAt = time.GetUtcNow(), RedactedMetadata = "{}", CreatedBy = actor.Id });
        await db.SaveChangesAsync(ct);
        return Dto(row);
    }

    public (string Name, string ContentType, string Text, bool Readable) Read(string fileName, byte[] content)
    {
        var name = Rules.Text(Path.GetFileName(fileName ?? ""), 160);
        var extension = Path.GetExtension(name).ToLowerInvariant();
        Rules.Require(CvTextExtractor.Extensions.Contains(extension), "invalid_file_type", "Upload a PDF, DOCX or TXT file.");
        Rules.Require(content.Length is > 0 and <= CvTextExtractor.MaxBytes, "invalid_file_size", "The file must be between 1 byte and 2 MB.");
        var (text, readable) = extractor.Extract(name, content);
        var contentType = extension switch { ".pdf" => "application/pdf", ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document", _ => "text/plain" };
        return (name, contentType, text, readable);
    }

    public static byte[] Decode(string? base64)
    {
        try { return Convert.FromBase64String(base64 ?? ""); }
        catch (FormatException) { throw new DomainException(422, "invalid_file_content", "The file content is not valid base64."); }
    }

    public async Task<AttachmentDto[]> ListAsync(string ownerType, Guid? ownerId, ActorDto actor, CancellationToken ct)
    {
        var rows = db.Set<DocumentAttachment>().AsNoTracking();
        switch (ownerType)
        {
            case "AiProposal":
                // Only the proposal owner; without an id, all attachments of the caller's own proposals.
                var own = db.Set<AiProposal>().Where(p => p.OwnerId == actor.Id && (ownerId == null || p.Id == ownerId)).Select(p => p.Id);
                rows = rows.Where(a => a.OwnerType == "AiProposal" && own.Contains(a.OwnerId));
                break;
            case "PurchaseOrder":
                Require(actor, OrderReaders);
                Rules.Require(ownerId.HasValue, "owner_required", "Choose a purchase order.");
                var proposals = db.Set<AiProposal>().Where(p => p.ResultId == ownerId && p.Status == "Executed").Select(p => p.Id);
                rows = rows.Where(a => (a.OwnerType == "PurchaseOrder" && a.OwnerId == ownerId) || (a.OwnerType == "AiProposal" && proposals.Contains(a.OwnerId)));
                break;
            case "Invoice":
                Require(actor, InvoiceReaders);
                Rules.Require(ownerId.HasValue, "owner_required", "Choose an invoice.");
                rows = rows.Where(a => a.OwnerType == "Invoice" && a.OwnerId == ownerId);
                break;
            default:
                throw new DomainException(422, "invalid_owner_type", "Choose PurchaseOrder, Invoice or AiProposal.");
        }
        return await rows.OrderBy(a => a.CreatedAt)
            .Select(a => new AttachmentDto(a.Id, a.OwnerType, a.OwnerId, a.FileName, a.ContentType, a.FileSize, a.ExtractionStatus, a.CreatedAt)).ToArrayAsync(ct);
    }

    public async Task<(string FileName, string ContentType, byte[] Content)> FileAsync(Guid id, ActorDto actor, CancellationToken ct)
    {
        var row = await db.Set<DocumentAttachment>().AsNoTracking().Where(a => a.Id == id)
            .Select(a => new { a.OwnerType, a.OwnerId, a.FileName, a.ContentType }).SingleOrDefaultAsync(ct);
        Rules.Require(row is not null, "not_found", "The record was not found.", 404);
        // Re-use the listing rules so a file is readable exactly when its owner's list shows it.
        var visible = row!.OwnerType switch
        {
            "AiProposal" => (await ListAsync("AiProposal", row.OwnerId, actor, ct)).Length > 0
                || await db.Set<AiProposal>().Where(p => p.Id == row.OwnerId && p.Status == "Executed" && p.ResultId != null).Select(p => p.ResultId)
                    .AnyAsync(ct) && OrderReaders.Any(actor.Permissions.Contains),
            "PurchaseOrder" => OrderReaders.Any(actor.Permissions.Contains),
            _ => InvoiceReaders.Any(actor.Permissions.Contains),
        };
        Rules.Require(visible, "not_found", "The record was not found.", 404);
        var content = await db.Set<DocumentAttachment>().Where(a => a.Id == id).Select(a => a.Content).SingleAsync(ct);
        return (row.FileName, row.ContentType, content);
    }

    private async Task RequireOwnerAsync(string ownerType, Guid ownerId, CancellationToken ct)
    {
        var exists = ownerType == "Invoice"
            ? await db.Set<Invoice>().AnyAsync(x => x.Id == ownerId, ct)
            : await db.Set<OrderRecord>().AnyAsync(x => x.Id == ownerId && x.Kind == "Purchase", ct);
        Rules.Require(exists, "not_found", "The record was not found.", 404);
    }

    private static void Require(ActorDto actor, string[] anyOf) =>
        Rules.Require(anyOf.Any(actor.Permissions.Contains), "permission_denied", "You may not access these documents.", 403);

    public static AttachmentDto Dto(DocumentAttachment a) => new(a.Id, a.OwnerType, a.OwnerId, a.FileName, a.ContentType, a.FileSize, a.ExtractionStatus, a.CreatedAt);
}
