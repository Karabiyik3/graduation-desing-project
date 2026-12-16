using Microsoft.AspNetCore.Mvc;
using Erp.Api.Identity;
using Erp.Api.Knowledge;
using Erp.Api.Modules;
using Erp.Contracts.Erp;

namespace Erp.Api.Platform;

/// <summary>B15: document attachments and AI purchase-draft proposals from a supplier document.</summary>
public static class AttachmentEndpoints
{
    // Base64 inflates a 2 MB file to about 2.7 MB; only these upload routes accept more than the global 128 KB.
    private const long UploadLimit = 3 * 1024 * 1024;

    public static void MapAttachmentEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var api = app.MapGroup("/api/v1").RequireAuthorization().WithTags("Documents (B15)");
        // Same command envelope as other writes: requestId idempotency, serializable transaction and audit.
        api.MapPost("/attachments", (Command<AttachmentInput> command, CommandExecutor executor, AttachmentService service, CancellationToken ct) =>
                executor.RunAsync("AttachDocument", command, AttachmentService.AnyWriter, actor => service.AddAsync(command.Data, actor, ct), ct))
            .WithName("AttachDocument").WithSummary("Attach a PDF/DOCX/TXT file (base64, max 2 MB) to a purchase order or invoice.")
            .WithMetadata(new RequestSizeLimitAttribute(UploadLimit)).ProducesProblem(403).ProducesProblem(404).ProducesProblem(422);
        api.MapGet("/attachments", async (string ownerType, Guid? ownerId, ActorAccess access, AttachmentService service, CancellationToken ct) =>
                await service.ListAsync(ownerType, ownerId, await access.ResolveAsync(ct), ct))
            .WithName("ListAttachments").WithSummary("Attachments of a purchase order (including its confirmed AI proposal), an invoice, or the caller's own AI proposals.");
        api.MapGet("/attachments/{id:guid}/file", async (Guid id, ActorAccess access, AttachmentService service, HttpContext http, CancellationToken ct) =>
            {
                var (fileName, contentType, content) = await service.FileAsync(id, await access.ResolveAsync(ct), ct);
                http.Response.Headers.CacheControl = "no-store";
                return Results.File(content, contentType, fileName);
            })
            .WithName("DownloadAttachment").ProducesProblem(404);
        api.MapPost("/ai/document-proposals", (DocumentProposalInput input, DocumentProposalService service, CancellationToken ct) => service.ProposeAsync(input, ct))
            .WithName("ProposeFromDocument").WithSummary("Read a supplier document with AI and prepare a purchase-draft proposal for the owner to confirm.")
            .WithMetadata(new RequestSizeLimitAttribute(UploadLimit)).ProducesProblem(403).ProducesProblem(422).ProducesProblem(502).ProducesProblem(503);
    }
}
