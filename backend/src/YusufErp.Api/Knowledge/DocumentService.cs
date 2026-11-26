using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using YusufErp.Api.Domain;
using YusufErp.Api.Identity;
using YusufErp.Contracts.Erp;

namespace YusufErp.Api.Knowledge;

public sealed record DocumentVersionDto(Guid VersionId, string Version, string Status, string FileName, string? FailureCode,
    DateTimeOffset CreatedAt, string? EmbeddingModel, bool NeedsReindex, int PassageCount, string[] Roles, bool IndexingQueued);
public sealed record DocumentDto(Guid DocumentId, string Title, Guid? ActiveVersionId, IReadOnlyList<DocumentVersionDto> Versions);
public sealed record RegisterResult(Guid DocumentId, Guid VersionId, string Status);
public sealed record LifecycleResult(Guid VersionId, string Status);

/// <summary>AI01 RegisterDocument, AI02 ActivateVersion and the SD25 lifecycle. Administrator only (SDD Table 15).</summary>
public sealed class DocumentService(KnowledgeStore store, ActorAccess access, IModelGateway model, IOptions<KnowledgeOptions> options)
{
    public const string ManagerRole = "Administrator";

    /// <summary>multipart/form-data: file (.txt/.md), title, version, roles (comma separated), documentId (optional).</summary>
    public async Task<RegisterResult> RegisterAsync(HttpContext http, CancellationToken ct)
    {
        var actor = await RequireManagerAsync(ct);
        var limit = options.Value.MaxUploadBytes;
        var sizeFeature = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (sizeFeature is { IsReadOnly: false }) sizeFeature.MaxRequestBodySize = limit + 64 * 1024;

        Rules.Require(http.Request.HasFormContentType, "form_required", "Send the document as multipart/form-data.", 415);
        var form = await http.Request.ReadFormAsync(ct);
        var file = form.Files["file"];
        Rules.Require(file is not null, "file_missing", "A document file is required.");
        Rules.Require(file!.Length <= limit, "file_too_large", $"The file exceeds {limit / 1024} KB.", 413);

        await using var stream = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);

        Guid? documentId = Guid.TryParse(form["documentId"].ToString(), out var parsed) ? parsed : null;
        var roles = form["roles"].SelectMany(v => (v ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToArray();
        return await RegisterCoreAsync(actor, documentId, form["title"].ToString(), form["version"].ToString(), roles, file.FileName, buffer.ToArray(), ct);
    }

    public async Task<IReadOnlyList<DocumentDto>> ListAsync(CancellationToken ct)
    {
        await RequireManagerAsync(ct);
        return await store.ListDocumentsAsync(model.EmbeddingModelId, ct);
    }

    public async Task<LifecycleResult> ActivateAsync(Guid versionId, CancellationToken ct)
    {
        await RequireManagerAsync(ct);
        return new(versionId, await store.ActivateAsync(versionId, ct));
    }

    public async Task<LifecycleResult> DeactivateAsync(Guid versionId, CancellationToken ct)
    {
        await RequireManagerAsync(ct);
        return new(versionId, await store.DeactivateAsync(versionId, ct));
    }

    public async Task<LifecycleResult> IndexAgainAsync(Guid versionId, CancellationToken ct)
    {
        var actor = await RequireManagerAsync(ct);
        var (target, status) = await store.QueueAgainAsync(versionId, actor.Id, ct);
        return new(target, status);
    }

    /// <summary>Development helper: registers the synthetic policy corpus (skips versions that already exist).</summary>
    public async Task<IReadOnlyList<RegisterResult>> LoadDemoCorpusAsync(CancellationToken ct)
    {
        var actor = await RequireManagerAsync(ct);
        var results = new List<RegisterResult>();
        foreach (var document in DemoCorpus.Documents)
        {
            try
            {
                results.Add(await RegisterCoreAsync(actor, null, document.Title, document.Version, document.Roles,
                    document.FileName, Encoding.UTF8.GetBytes(document.Text), ct));
            }
            catch (DomainException ex) when (ex.Status == 409)
            {
                results.Add(new RegisterResult(Guid.Empty, Guid.Empty, "skipped: " + ex.Message));
            }
        }
        return results;
    }

    private async Task<RegisterResult> RegisterCoreAsync(ActorDto actor, Guid? documentId, string title, string version,
        IReadOnlyCollection<string> roles, string fileName, byte[] content, CancellationToken ct)
    {
        title = title.Trim();
        version = version.Trim();
        Rules.Require(title.Length is > 0 and <= 200, "invalid_title", "A title of at most 200 characters is required.");
        Rules.Require(version.Length is > 0 and <= 40, "invalid_version", "A version label of at most 40 characters is required.");
        Rules.Require(roles.Count > 0, "roles_required", "Assign at least one application role.");

        var roleIds = await store.RoleIdsAsync(roles, ct);
        var unknown = roles.Where(r => !roleIds.ContainsKey(r)).ToArray();
        Rules.Require(unknown.Length == 0, "unknown_role", "Unknown role(s): " + string.Join(", ", unknown));

        var safeName = Path.GetFileName(fileName);
        Rules.Require(TextChunker.SupportedTypes.TryGetValue(Path.GetExtension(safeName), out var contentType),
            "unsupported_format", "Only UTF-8 .txt and .md documents are supported in this version.", 415);
        Rules.Require(safeName.Length <= 260, "invalid_file_name", "The file name is too long.");
        Rules.Require(content.Length <= options.Value.MaxUploadBytes, "file_too_large", "The file exceeds the configured limit.", 413);
        var text = TextChunker.Decode(content);
        Rules.Require(text is not null && TextChunker.Split(text).Count > 0, "unreadable", "No readable UTF-8 text was found in the file.");

        var sha = Convert.ToHexStringLower(SHA256.HashData(content));
        var (docId, versionId) = await store.InsertVersionAsync(
            new NewVersion(documentId, title, version, safeName, contentType!, sha, content, roleIds.Values.ToArray()), actor.Id, ct);
        return new RegisterResult(docId, versionId, "Queued");
    }

    private async Task<ActorDto> RequireManagerAsync(CancellationToken ct)
    {
        var actor = await access.ResolveAsync(ct);
        Rules.Require(actor.Roles.Contains(ManagerRole), "permission_denied", "Document management requires the Administrator role.", 403);
        return actor;
    }
}
