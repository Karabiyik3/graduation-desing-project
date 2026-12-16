using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Identity;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Modules;

/// <summary>Internal purchase requests. Purchasing groups open requests into one draft purchase order, which then goes through the normal approval.</summary>
public sealed class PurchaseRequestService(ErpDbContext db, CommerceService commerce)
{
    public static bool CanBuy(ActorDto actor) => actor.Permissions.Contains(Capabilities.Purchase) || actor.Permissions.Contains(Capabilities.PurchaseDraft);

    public async Task<PurchaseRequestDto> CreateAsync(PurchaseRequestInput input, CancellationToken ct)
    {
        Rules.Positive(input.Quantity); Rules.Precision(input.Quantity, 4);
        var product = Rules.Found(await db.Set<Product>().FindAsync([input.ProductId], ct));
        Rules.Require(product.Active, "inactive_product", "The product is inactive.");
        var row = new PurchaseRequest { ProductId = product.Id, Quantity = input.Quantity, Reason = Rules.Text(input.Reason, 500) };
        row.Number = $"PR-{row.Id.ToString("N")[..8].ToUpperInvariant()}";
        db.Add(row); await db.SaveChangesAsync(ct);
        return Dto(row);
    }

    public async Task<OrderDto> ConvertAsync(ConvertRequestsInput input, CancellationToken ct)
    {
        Rules.Items(input.Items); Rules.Distinct(input.Items.Select(x => x.RequestId));
        await db.LockAsync<PurchaseRequest>(input.Items.Select(x => x.RequestId), ct);
        var rows = new List<(PurchaseRequest Row, ConvertRequestItem Item)>();
        foreach (var item in input.Items)
        {
            var row = Rules.Found(await db.Set<PurchaseRequest>().FindAsync([item.RequestId], ct));
            Rules.Version(row.Version, item.ExpectedVersion);
            Rules.Require(row.Status == "Open", "request_closed", "Only an open request can be ordered.", 409);
            rows.Add((row, item));
        }
        var lines = rows.GroupBy(x => x.Row.ProductId).Select(g =>
        {
            Rules.Require(g.Select(x => (x.Item.UnitPrice, x.Item.DemoTaxRate)).Distinct().Count() == 1, "inconsistent_price", "Requests for the same product need the same price.");
            return new OrderItem(g.Key, g.Sum(x => x.Row.Quantity), g.First().Item.UnitPrice, g.First().Item.DemoTaxRate);
        }).ToArray();
        var order = await commerce.SaveAsync(new OrderInput(null, null, input.Number, "Purchase", input.SupplierId, lines, Note: "From requests " + string.Join(", ", rows.Select(x => x.Row.Number))), ct);
        foreach (var (row, _) in rows) { row.Status = "Ordered"; row.OrderId = order.Id; }
        await db.SaveChangesAsync(ct);
        return order;
    }

    public async Task<PurchaseRequestDto> RejectAsync(Guid id, DecisionInput input, CancellationToken ct)
    {
        await db.LockAsync<PurchaseRequest>([id], ct);
        var row = Rules.Found(await db.Set<PurchaseRequest>().FindAsync([id], ct));
        Rules.Version(row.Version, input.ExpectedVersion);
        Rules.Require(row.Status == "Open", "request_closed", "Only an open request can be rejected.", 409);
        row.Status = "Rejected"; row.DecisionNote = Rules.Text(input.Reason, 500);
        await db.SaveChangesAsync(ct);
        return Dto(row);
    }

    public static PurchaseRequestDto Dto(PurchaseRequest x) => new(x.Id, x.Number, x.ProductId, x.Quantity, x.Reason, x.Status, x.OrderId, x.DecisionNote, x.Version, x.CreatedAt, x.CreatedBy);
}

/// <summary>Files attached to invoices, orders and employee records, stored in the database like CV uploads.</summary>
public sealed class FileAttachmentService(ErpDbContext db)
{
    public const int MaxBytes = 2 * 1024 * 1024;
    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf", [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".txt"] = "text/plain", [".csv"] = "text/csv",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    };

    /// <summary>Who may see or change files of a record: finance for invoices, the order's own department for orders, HR for employees.</summary>
    public async Task EnsureAccessAsync(ActorDto actor, string targetType, Guid targetId, CancellationToken ct)
    {
        bool Has(params string[] caps) => caps.Any(actor.Permissions.Contains);
        switch (targetType)
        {
            case "Invoice":
                Rules.Found(await db.Set<Invoice>().FindAsync([targetId], ct));
                Rules.Require(Has(Capabilities.Finance, Capabilities.FinanceRead), "permission_denied", "Only finance can open invoice files.", 403);
                break;
            case "Order":
                var order = Rules.Found(await db.Set<OrderRecord>().FindAsync([targetId], ct));
                Rules.Require(order.Kind == "Sales" ? Has(Capabilities.Sales) : Has(Capabilities.Purchase, Capabilities.PurchaseDraft), "permission_denied", "This order belongs to another department.", 403);
                break;
            case "Employee":
                Rules.Found(await db.Set<Employee>().FindAsync([targetId], ct));
                Rules.Require(Has(Capabilities.Hr), "permission_denied", "Only HR can open employee files.", 403);
                break;
            default:
                throw new DomainException(422, "invalid_target", "Attach files to an invoice, an order or an employee.");
        }
    }

    public async Task<FileAttachmentDto> AddAsync(FileAttachmentInput input, ActorDto actor, CancellationToken ct)
    {
        await EnsureAccessAsync(actor, input.TargetType, input.TargetId, ct);
        var name = Path.GetFileName(Rules.Text(input.FileName, 160));
        Rules.Require(Types.TryGetValue(Path.GetExtension(name), out var contentType), "unsupported_file", "Use PDF, PNG, JPG, TXT, CSV, DOCX or XLSX.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(input.ContentBase64 ?? ""); }
        catch (FormatException) { throw new DomainException(422, "invalid_file", "The file content is not valid base64."); }
        Rules.Require(bytes.Length is > 0 and <= MaxBytes, "file_too_large", "Files must be between 1 byte and 2 MB.");
        var row = new FileAttachment { TargetType = input.TargetType, TargetId = input.TargetId, FileName = name, ContentType = contentType!, FileSize = bytes.Length, Content = bytes };
        db.Add(row); await db.SaveChangesAsync(ct);
        return Dto(row);
    }

    public async Task<FileAttachmentDto> RemoveAsync(Guid id, VersionInput input, ActorDto actor, CancellationToken ct)
    {
        var row = Rules.Found(await db.Set<FileAttachment>().FindAsync([id], ct));
        await EnsureAccessAsync(actor, row.TargetType, row.TargetId, ct);
        Rules.Version(row.Version, input.ExpectedVersion);
        Rules.Require(row.Active, "attachment_removed", "The file is already removed.", 409);
        row.Active = false; await db.SaveChangesAsync(ct);
        return Dto(row);
    }

    public static FileAttachmentDto Dto(FileAttachment x) => new(x.Id, x.TargetType, x.TargetId, x.FileName, x.ContentType, x.FileSize, x.CreatedAt, x.Version);
}
