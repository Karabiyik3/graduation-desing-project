using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Identity;
using Erp.Api.Modules;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;
using Erp.Api.Configuration;
using Microsoft.Extensions.Options;

namespace Erp.Api.Platform;

public sealed record RequiredCapabilities(string[] AnyOf);
public sealed record SheetExport(string Title, string[][] Rows);

public static class ErpEndpoints
{
    private static T Service<T>(HttpContext context) where T : notnull => context.RequestServices.GetRequiredService<T>();
    private static Guid Id(HttpContext context) => Guid.Parse((string)context.Request.RouteValues["id"]!);
    private static ActorDto Actor(HttpContext context) => (ActorDto)context.Items[typeof(ActorDto)]!;
    private static RouteHandlerBuilder Needs(this RouteHandlerBuilder endpoint, params string[] anyOf) => endpoint.WithMetadata(new RequiredCapabilities(anyOf));

    private static RouteHandlerBuilder Command<TIn, TOut>(RouteGroupBuilder group, string path, string operation, string[] capabilities,
        Func<Command<TIn>, ActorDto, HttpContext, CancellationToken, Task<TOut>> handler, string method = "POST") =>
        group.MapMethods(path, [method], (Command<TIn> command, HttpContext context, CommandExecutor executor, CancellationToken ct) =>
            executor.RunAsync(operation, command, capabilities, actor => handler(command, actor, context, ct), ct,
                context.Request.RouteValues["id"]?.ToString(), actor => AuthorizeInput(command.Data, actor, context.Request.RouteValues.ContainsKey("id"))))
            .Needs(capabilities).WithName(operation).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409).ProducesProblem(422).ProducesProblem(503);

    public static void MapErpEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization().AddEndpointFilter(async (invocation, next) =>
        {
            var context = invocation.HttpContext;
            var permissions = context.GetEndpoint()?.Metadata.GetMetadata<RequiredCapabilities>()?.AnyOf ?? [];
            context.Items[typeof(ActorDto)] = await Service<ActorAccess>(context).RequireAsync(context.RequestAborted, permissions);
            return await next(invocation);
        });
        var identity = api.MapGroup("").WithTags("Identity");
        identity.MapGet("/me", (HttpContext context) => Actor(context)).WithName("ResolveActor");
        identity.MapGet("/users", async (ErpDbContext db, ReportService report, IdentityService identityService, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
        {
            var users = await report.PageAsync(db.Set<AppUser>().OrderBy(x => x.DisplayName).ThenBy(x => x.Id).Select(x => new { x.Id, x.DisplayName, x.Active, x.Version,
                Roles = (from userRole in db.Set<UserRole>() join role in db.Set<Role>() on userRole.RoleId equals role.Id where userRole.UserId == x.Id orderby role.Name select role.Name).ToArray() }), page, pageSize, ct);
            var emails = await identityService.EmailsAsync(ct);
            return new PageDto<object>(users.Items.Select(x => (object)new { x.Id, x.DisplayName, x.Active, x.Version, x.Roles, Email = emails.GetValueOrDefault(x.Id) }).ToArray(),
                users.Page, users.PageSize, users.Total, users.QueriedAtUtc);
        }).Needs(Capabilities.Users);
        identity.MapGet("/roles", (ErpDbContext db, CancellationToken ct) => db.Set<Role>().OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }).ToArrayAsync(ct)).Needs(Capabilities.Users);
        identity.MapPost("/users", async (Command<UserInput> command, IdentityService service, CommandExecutor executor, CancellationToken ct) =>
        {
            Rules.Require(command.Data is not null, "invalid_command", "A command data object is required.");
            // Verify managed identity before opening the business transaction; permission is checked again inside it.
            await service.VerifySubjectAsync(command.Data!.AuthSubject, ct);
            return await executor.RunAsync("ProvisionAccount", command, [Capabilities.Users], _ => service.ProvisionAsync(command.Data, ct), ct);
        }).Needs(Capabilities.Users).WithName("ProvisionAccount");
        Command<RolesInput, EntityResult>(identity, "/users/{id:guid}/roles", "ChangeRoles", [Capabilities.Users],
            (c, _, h, ct) => Service<IdentityService>(h).RolesAsync(Id(h), c.Data, ct), "PUT");

        var inventory = api.MapGroup("").WithTags("Inventory");
        Command<ProductInput, EntityResult>(inventory, "/products", "SaveProduct", [Capabilities.Master], (c, _, h, ct) => Service<ReferenceService>(h).ProductAsync(c.Data, ct));
        Command<ProductInput, EntityResult>(inventory, "/products/{id:guid}", "UpdateProduct", [Capabilities.Master], (c, _, h, ct) => Service<ReferenceService>(h).ProductAsync(c.Data with { Id = Id(h) }, ct), "PUT");
        Command<WarehouseInput, EntityResult>(inventory, "/warehouses", "SaveWarehouse", [Capabilities.Master], (c, _, h, ct) => Service<ReferenceService>(h).WarehouseAsync(c.Data, ct));
        Command<WarehouseInput, EntityResult>(inventory, "/warehouses/{id:guid}", "UpdateWarehouse", [Capabilities.Master], (c, _, h, ct) => Service<ReferenceService>(h).WarehouseAsync(c.Data with { Id = Id(h) }, ct), "PUT");
        inventory.MapGet("/products", (ErpDbContext db, ReportService report, string? search, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<Product>().Where(x => search == null || x.Code.Contains(search) || x.Name.Contains(search)).OrderBy(x => x.Code)
                .Select(x => new ProductDto(x.Id, x.Code, x.Name, x.Unit, x.ReorderLevel, x.Active, x.Version, x.SalePrice, x.BinLocation, x.PurchaseUnit, x.PurchaseFactor)), page, pageSize, ct)).Needs(Capabilities.Master, Capabilities.StockRead);
        inventory.MapGet("/warehouses", (ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<Warehouse>().OrderBy(x => x.Code).Select(x => new WarehouseDto(x.Id, x.Code, x.Name, x.Active, x.Version, x.City)), page, pageSize, ct)).Needs(Capabilities.Master, Capabilities.StockRead);
        inventory.MapGet("/inventory", (ReportService report, Guid? productId, Guid? warehouseId, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(report.Inventory(productId, warehouseId), page, pageSize, ct)).Needs(Capabilities.StockRead);
        Command<MovementInput, MovementResult>(inventory, "/stock-movements", "ApplyMovement", [Capabilities.StockMove], (c, _, h, ct) => Service<InventoryService>(h).ManualAsync(c.Data, c.RequestId, ct));
        Command<ReversalInput, MovementResult>(inventory, "/stock-movements/{id:guid}/reversal", "ReverseMovement", [Capabilities.StockMove], (c, _, h, ct) => Service<InventoryService>(h).ReverseAsync(Id(h), c.Data, c.RequestId, ct));
        inventory.MapGet("/stock-movements", (ErpDbContext db, ReportService report, Guid? productId, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<StockLine>().Where(x => !productId.HasValue || x.ProductId == productId).OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
                .Select(x => new { x.Id, x.MovementId, x.ProductId, x.WarehouseId, x.SignedQuantity, x.SignedValue, x.CreatedAt,
                    MovementKind = db.Set<StockMovement>().Where(m => m.Id == x.MovementId).Select(m => m.Kind).FirstOrDefault() }), page, pageSize, ct)).Needs(Capabilities.StockRead);

        var commerce = api.MapGroup("").WithTags("Commerce");
        Command<PartnerInput, EntityResult>(commerce, "/partners", "SavePartner", [Capabilities.Sales, Capabilities.Purchase], SavePartner);
        Command<PartnerInput, EntityResult>(commerce, "/partners/{id:guid}", "UpdatePartner", [Capabilities.Sales, Capabilities.Purchase], (c, a, h, ct) => SavePartner(c with { Data = c.Data with { Id = Id(h) } }, a, h, ct), "PUT");
        Command<OrderInput, OrderDto>(commerce, "/orders", "SaveOrder", [Capabilities.Sales, Capabilities.Purchase, Capabilities.PurchaseDraft], SaveOrder);
        Command<OrderInput, OrderDto>(commerce, "/orders/{id:guid}", "UpdateOrder", [Capabilities.Sales, Capabilities.Purchase], (c, a, h, ct) => SaveOrder(c with { Data = c.Data with { Id = Id(h) } }, a, h, ct), "PUT");
        Command<VersionInput, OrderDto>(commerce, "/purchase-orders/{id:guid}/submit", "SubmitPurchase", [Capabilities.Purchase], (c, _, h, ct) => Service<CommerceService>(h).SubmitAsync(Id(h), c.Data, ct));
        Command<DecisionInput, OrderDto>(commerce, "/purchase-orders/{id:guid}/decision", "DecidePurchase", [Capabilities.Approve], (c, a, h, ct) => Service<CommerceService>(h).DecideAsync(Id(h), c.Data, a.Id, ct));
        Command<FulfilmentInput, FulfilmentResult>(commerce, "/sales-orders/{id:guid}/deliveries", "Deliver", [Capabilities.Deliver], (c, _, h, ct) => Service<CommerceService>(h).FulfilAsync(Id(h), c.Data, c.RequestId, false, ct));
        Command<CancelInput, OrderDto>(commerce, "/orders/{id:guid}/cancel", "CancelOrder", [Capabilities.Sales, Capabilities.Purchase], async (c, a, h, ct) =>
        {
            var kind = Rules.Found(await Service<ErpDbContext>(h).Set<OrderRecord>().FindAsync([Id(h)], ct)).Kind;
            Rules.Require(a.Permissions.Contains(kind == "Sales" ? Capabilities.Sales : Capabilities.Purchase), "permission_denied", "Cancelling this order is not permitted.", 403);
            return await Service<CommerceService>(h).CancelAsync(Id(h), c.Data, ct);
        });
        Command<VersionInput, OrderDto>(commerce, "/sales-orders/{id:guid}/confirm", "ConfirmQuote", [Capabilities.Sales], (c, _, h, ct) => Service<CommerceService>(h).ConfirmQuoteAsync(Id(h), c.Data, ct));
        Command<ReturnInput, ReturnResult>(commerce, "/sales-orders/{id:guid}/returns", "ReturnSales", [Capabilities.Deliver], (c, _, h, ct) => Service<CommerceService>(h).ReturnAsync(Id(h), c.Data, c.RequestId, false, ct));
        Command<ReturnInput, ReturnResult>(commerce, "/purchase-orders/{id:guid}/returns", "ReturnPurchase", [Capabilities.Receive], (c, _, h, ct) => Service<CommerceService>(h).ReturnAsync(Id(h), c.Data, c.RequestId, true, ct));
        commerce.MapGet("/orders/{id:guid}/returns", async (Guid id, HttpContext h, ErpDbContext db, CancellationToken ct) =>
        {
            var kind = Rules.Found(await db.Set<OrderRecord>().FindAsync([id], ct)).Kind;
            var permissions = Actor(h).Permissions;
            Rules.Require(kind == "Sales" ? permissions.Contains(Capabilities.Sales) || permissions.Contains(Capabilities.Deliver) : permissions.Contains(Capabilities.Purchase) || permissions.Contains(Capabilities.Receive),
                "permission_denied", "Return history is not permitted.", 403);
            return await db.Set<OrderReturn>().Where(x => x.OrderId == id).OrderBy(x => x.CreatedAt).Select(x => new { x.Id, x.Kind, x.ReceiptId, x.WarehouseId, x.Reason, x.CreatedAt, x.JournalId,
                Lines = db.Set<OrderReturnLine>().Where(l => l.ReturnId == x.Id).Select(l => new { l.OrderLineId, l.Quantity, l.UnitCost }).ToArray() }).ToArrayAsync(ct);
        }).Needs(Capabilities.Sales, Capabilities.Purchase, Capabilities.Deliver, Capabilities.Receive);
        Command<PurchaseRequestInput, PurchaseRequestDto>(commerce, "/purchase-requests", "RequestPurchase", [Capabilities.StockRead, Capabilities.Production, Capabilities.OwnLeave, Capabilities.Purchase, Capabilities.PurchaseDraft],
            (c, _, h, ct) => Service<PurchaseRequestService>(h).CreateAsync(c.Data, ct));
        Command<ConvertRequestsInput, OrderDto>(commerce, "/purchase-requests/order", "OrderPurchaseRequests", [Capabilities.Purchase, Capabilities.PurchaseDraft],
            (c, _, h, ct) => Service<PurchaseRequestService>(h).ConvertAsync(c.Data, ct));
        Command<DecisionInput, PurchaseRequestDto>(commerce, "/purchase-requests/{id:guid}/reject", "RejectPurchaseRequest", [Capabilities.Purchase, Capabilities.PurchaseDraft],
            (c, _, h, ct) => Service<PurchaseRequestService>(h).RejectAsync(Id(h), c.Data, ct));
        commerce.MapGet("/purchase-requests", (HttpContext h, ErpDbContext db, CancellationToken ct) =>
        {
            var actor = Actor(h);
            var all = PurchaseRequestService.CanBuy(actor);
            return db.Set<PurchaseRequest>().AsNoTracking().Where(x => all || x.CreatedBy == actor.Id).OrderByDescending(x => x.CreatedAt).Take(500)
                .Select(x => new PurchaseRequestDto(x.Id, x.Number, x.ProductId, x.Quantity, x.Reason, x.Status, x.OrderId, x.DecisionNote, x.Version, x.CreatedAt, x.CreatedBy)).ToArrayAsync(ct);
        }).Needs(Capabilities.StockRead, Capabilities.Production, Capabilities.OwnLeave, Capabilities.Purchase, Capabilities.PurchaseDraft).WithName("ListPurchaseRequests");
        commerce.MapGet("/lots/{lot}", async (string lot, ErpDbContext db, CancellationToken ct) =>
        {
            var received = await (from line in db.Set<ReceiptLine>() join receipt in db.Set<Receipt>() on line.ReceiptId equals receipt.Id
                join source in db.Set<OrderLine>() on line.OrderLineId equals source.Id join order in db.Set<OrderRecord>() on receipt.OrderId equals order.Id
                where line.Lot == lot select new LotTrace(lot, "Receipt", order.Id, order.Number, order.PartnerId, source.ProductId, line.Quantity, receipt.CreatedAt)).ToArrayAsync(ct);
            var delivered = await (from line in db.Set<DeliveryLine>() join delivery in db.Set<Delivery>() on line.DeliveryId equals delivery.Id
                join source in db.Set<OrderLine>() on line.OrderLineId equals source.Id join order in db.Set<OrderRecord>() on delivery.OrderId equals order.Id
                where line.Lot == lot select new LotTrace(lot, "Delivery", order.Id, order.Number, order.PartnerId, source.ProductId, line.Quantity, delivery.CreatedAt)).ToArrayAsync(ct);
            return received.Concat(delivered).OrderBy(x => x.PostedAt).ToArray();
        }).Needs(Capabilities.StockRead).WithName("TraceLot");
        var files = api.MapGroup("").WithTags("Files");
        Command<FileAttachmentInput, FileAttachmentDto>(files, "/files", "AddAttachment", [Capabilities.Finance, Capabilities.Sales, Capabilities.Purchase, Capabilities.PurchaseDraft, Capabilities.Hr],
            (c, a, h, ct) => Service<FileAttachmentService>(h).AddAsync(c.Data, a, ct));
        Command<VersionInput, FileAttachmentDto>(files, "/files/{id:guid}/remove", "RemoveAttachment", [Capabilities.Finance, Capabilities.Sales, Capabilities.Purchase, Capabilities.PurchaseDraft, Capabilities.Hr],
            (c, a, h, ct) => Service<FileAttachmentService>(h).RemoveAsync(Id(h), c.Data, a, ct));
        files.MapGet("/files", async (HttpContext h, ErpDbContext db, FileAttachmentService service, string targetType, Guid targetId, CancellationToken ct) =>
        {
            await service.EnsureAccessAsync(Actor(h), targetType, targetId, ct);
            return await db.Set<FileAttachment>().AsNoTracking().Where(x => x.TargetType == targetType && x.TargetId == targetId && x.Active).OrderBy(x => x.CreatedAt)
                .Select(x => new FileAttachmentDto(x.Id, x.TargetType, x.TargetId, x.FileName, x.ContentType, x.FileSize, x.CreatedAt, x.Version)).ToArrayAsync(ct);
        }).Needs(Capabilities.Finance, Capabilities.FinanceRead, Capabilities.Sales, Capabilities.Purchase, Capabilities.PurchaseDraft, Capabilities.Hr).WithName("ListFiles");
        files.MapGet("/files/{id:guid}/file", async (Guid id, HttpContext h, ErpDbContext db, FileAttachmentService service, TimeProvider time, CancellationToken ct) =>
        {
            var row = Rules.Found(await db.Set<FileAttachment>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.Active, ct));
            await service.EnsureAccessAsync(Actor(h), row.TargetType, row.TargetId, ct);
            if (row.TargetType == "Employee") await AuditReadAsync(db, Actor(h).Id, "DownloadEmployeeFile", id, time, ct);
            h.Response.Headers.CacheControl = "no-store";
            return Results.File(row.Content, row.ContentType, row.FileName);
        }).Needs(Capabilities.Finance, Capabilities.FinanceRead, Capabilities.Sales, Capabilities.Purchase, Capabilities.PurchaseDraft, Capabilities.Hr).WithName("DownloadFile");
        Command<FulfilmentInput, FulfilmentResult>(commerce, "/purchase-orders/{id:guid}/receipts", "Receive", [Capabilities.Receive], (c, _, h, ct) => Service<CommerceService>(h).FulfilAsync(Id(h), c.Data, c.RequestId, true, ct));
        commerce.MapGet("/partners", (HttpContext h, ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
        {
            var permissions = Actor(h).Permissions;
            return report.PageAsync(db.Set<Partner>().Where(x => x.Kind == "Customer" ? permissions.Contains(Capabilities.Sales) : permissions.Contains(Capabilities.Purchase) || permissions.Contains(Capabilities.PurchaseDraft)).OrderBy(x => x.Code)
                .Select(x => new PartnerDto(x.Id, x.Kind, x.Code, x.Name, x.Active, x.Version, x.TaxNumber, x.City, x.PaymentTermDays, x.CreditLimit, x.DiscountRate)), page, pageSize, ct);
        }).Needs(Capabilities.Sales, Capabilities.Purchase, Capabilities.PurchaseDraft);
        commerce.MapGet("/orders", (HttpContext h, ErpDbContext db, ReportService report, string? kind, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
        {
            var permissions = Actor(h).Permissions;
            return report.PageAsync(db.Set<OrderRecord>().Where(x => kind == null || x.Kind == kind)
                .Where(x => permissions.Contains(Capabilities.CommercialSummary) || (x.Kind == "Sales" ? permissions.Contains(Capabilities.Sales) : permissions.Contains(Capabilities.Purchase)))
                .OrderBy(x => x.Number).Select(x => new OrderDto(x.Id, x.Number, x.Kind, x.PartnerId, x.Status, x.Net, x.Tax, x.Version, x.CreatedAt, x.WarehouseId, x.Note, x.ValidUntil, x.CancelReason, x.Currency, x.ExchangeRate)), page, pageSize, ct);
        }).Needs(Capabilities.Sales, Capabilities.Purchase, Capabilities.CommercialSummary);
        commerce.MapGet("/orders/{id:guid}", async (Guid id, HttpContext h, ErpDbContext db, ReportService report, CancellationToken ct) =>
        {
            var kind = Rules.Found(await db.Set<OrderRecord>().FindAsync([id], ct)).Kind;
            Rules.Require(Actor(h).Permissions.Contains(kind == "Sales" ? Capabilities.Sales : Capabilities.Purchase), "permission_denied", "Order detail is not permitted.", 403);
            return await report.OrderAsync(id, ct);
        }).Needs(Capabilities.Sales, Capabilities.Purchase);
        commerce.MapGet("/fulfilment/orders", (HttpContext h, ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
        {
            var permissions = Actor(h).Permissions;
            return report.PageAsync(db.Set<OrderRecord>().Where(x => x.Kind == "Sales" ? permissions.Contains(Capabilities.Deliver) : permissions.Contains(Capabilities.Receive)).OrderBy(x => x.Number)
                .Select(x => new { x.Id, x.Number, x.Kind, x.Status, x.Version }), page, pageSize, ct);
        }).Needs(Capabilities.Deliver, Capabilities.Receive);
        commerce.MapGet("/fulfilment/orders/{id:guid}", async (Guid id, HttpContext h, ErpDbContext db, CancellationToken ct) =>
        {
            var order = Rules.Found(await db.Set<OrderRecord>().FindAsync([id], ct));
            Rules.Require(Actor(h).Permissions.Contains(order.Kind == "Sales" ? Capabilities.Deliver : Capabilities.Receive), "permission_denied", "Fulfilment is not permitted.", 403);
            var lines = await db.Set<OrderLine>().Where(x => x.OrderId == id).Select(x => new { x.Id, x.ProductId, x.Quantity,
                Fulfilled = (order.Kind == "Sales" ? db.Set<DeliveryLine>().Where(y => y.OrderLineId == x.Id).Sum(y => y.Quantity) : db.Set<ReceiptLine>().Where(y => y.OrderLineId == x.Id).Sum(y => y.Quantity))
                    - db.Set<OrderReturnLine>().Where(y => y.OrderLineId == x.Id).Sum(y => y.Quantity) }).ToArrayAsync(ct);
            return new { order.Id, order.Number, order.Kind, order.Status, order.Version, lines };
        }).Needs(Capabilities.Deliver, Capabilities.Receive);

        var finance = api.MapGroup("").WithTags("Finance");
        finance.MapGet("/journals", (ReportService reports, Guid? sourceId, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            reports.JournalsAsync(sourceId, page, pageSize, ct)).Needs(Capabilities.FinanceRead).WithName("ListJournals");
        finance.MapGet("/journals/{id:guid}", (Guid id, ReportService reports, CancellationToken ct) =>
            reports.JournalAsync(id, ct)).Needs(Capabilities.FinanceRead).WithName("GetJournal");
        Command<JournalInput, EntityResult>(finance, "/journals", "PostJournal", [Capabilities.Finance], (c, _, h, ct) => Service<FinanceService>(h).ManualAsync(c.Data, c.RequestId, ct));
        Command<ReversalInput, EntityResult>(finance, "/journals/{id:guid}/reversal", "ReverseJournal", [Capabilities.Finance], (c, _, h, ct) => Service<FinanceService>(h).ReverseAsync(Id(h), c.Data, c.RequestId, ct));
        Command<BudgetInput, BudgetDto>(finance, "/budgets", "SaveBudget", [Capabilities.Finance], (c, _, h, ct) => Service<FinanceService>(h).BudgetAsync(c.Data, ct));
        finance.MapGet("/budgets", (ErpDbContext db, int year, CancellationToken ct) =>
        {
            var prefix = $"{year:D4}-";
            return db.Set<Budget>().AsNoTracking().Where(x => x.Period.StartsWith(prefix)).OrderBy(x => x.Period)
                .Select(x => new BudgetDto(x.Id, x.AccountId, x.Period, x.Amount, x.Version)).ToArrayAsync(ct);
        }).Needs(Capabilities.Finance, Capabilities.FinanceRead, Capabilities.FinanceSummary).WithName("ListBudgets");
        Command<InvoiceInput, InvoiceResult>(finance, "/invoices", "PostInvoice", [Capabilities.Finance], (c, _, h, ct) => Service<FinanceService>(h).InvoiceAsync(c.Data, c.RequestId, ct));
        Command<PaymentInput, PaymentResult>(finance, "/payments", "AllocatePayment", [Capabilities.Finance], (c, _, h, ct) => Service<FinanceService>(h).PaymentAsync(c.Data, c.RequestId, ct));
        finance.MapGet("/accounts", (ErpDbContext db, CancellationToken ct) => db.Set<Account>().Where(x => x.Active).OrderBy(x => x.Code).Select(x => new AccountDto(x.Id, x.Code, x.Name, x.Kind)).ToArrayAsync(ct)).Needs(Capabilities.Finance, Capabilities.FinanceRead);
        finance.MapGet("/finance/sources", (ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<OrderRecord>().Where(x => x.Status == "Approved" || x.Status == "Confirmed" || x.Status == "Fulfilled").OrderBy(x => x.Number)
                .Select(x => new { x.Id, x.Number, x.Kind, x.PartnerId, x.Status, x.Version }), page, pageSize, ct)).Needs(Capabilities.Finance);
        finance.MapGet("/finance/sources/{id:guid}", async (Guid id, ErpDbContext db, ReportService report, CancellationToken ct) =>
        {
            var order = await report.OrderAsync(id, ct);
            Rules.Require(order.Order.Status is "Approved" or "Confirmed" or "Fulfilled", "invalid_invoice_source", "The source is not eligible.", 409);
            var receipts = await db.Set<Receipt>().Where(x => x.OrderId == id).Select(x => new { x.Id, x.OrderId, x.MovementId, x.JournalId,
                Lines = db.Set<ReceiptLine>().Where(line => line.ReceiptId == x.Id).Select(line => new { line.OrderLineId,
                    Quantity = line.Quantity - db.Set<OrderReturnLine>().Where(r => r.ReceiptId == x.Id && r.OrderLineId == line.OrderLineId).Sum(r => r.Quantity), line.UnitCost }).ToArray() }).ToArrayAsync(ct);
            var invoiced = await (from line in db.Set<InvoiceLine>() join invoice in db.Set<Invoice>() on line.InvoiceId equals invoice.Id
                where invoice.OrderId == id group line by new { line.ProductId, invoice.ReceiptId } into g
                select new { g.Key.ProductId, g.Key.ReceiptId, Quantity = g.Sum(x => x.Quantity), Net = g.Sum(x => x.Net), Tax = g.Sum(x => x.Tax) }).ToArrayAsync(ct);
            return new { order, receipts, invoiced };
        }).Needs(Capabilities.Finance);
        finance.MapGet("/invoices", (ErpDbContext db, ReportService report, Guid? partnerId, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<Invoice>().Where(x => !partnerId.HasValue || x.PartnerId == partnerId).OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
                .Select(x => new { x.Id, x.Number, x.Kind, x.PartnerId, x.OrderId, x.ReceiptId, x.Total, x.Status, x.JournalId, Outstanding = x.Total - db.Set<Allocation>().Where(a => a.InvoiceId == x.Id).Sum(a => a.Amount) - db.Set<CreditNote>().Where(c => c.InvoiceId == x.Id).Sum(c => c.Total), x.CreatedAt, x.DueDate }), page, pageSize, ct)).Needs(Capabilities.FinanceRead);
        Command<CreditNoteInput, CreditNoteResult>(finance, "/invoices/{id:guid}/credit-notes", "IssueCreditNote", [Capabilities.Finance],
            (c, _, h, ct) => Service<FinanceService>(h).CreditNoteAsync(Id(h), c.Data, c.RequestId, Service<InventoryService>(h), ct));
        finance.MapGet("/credit-notes", (ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<CreditNote>().OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Select(x => new { x.Id, x.Number, x.InvoiceId, x.PartnerId, x.Reason, x.Net, x.Tax, x.Total, x.JournalId, x.MovementId, x.WarehouseId, x.CreatedAt,
                Lines = db.Set<CreditNoteLine>().Where(l => l.CreditNoteId == x.Id).Select(l => new { l.ProductId, l.Quantity, l.UnitPrice, l.DemoTaxRate }).ToArray() }), page, pageSize, ct)).Needs(Capabilities.FinanceRead);
        finance.MapGet("/finance/reports", (ReportService report, string kind, DateTimeOffset from, DateTimeOffset to, int page = 1, int pageSize = 25, CancellationToken ct = default) => report.FinanceAsync(kind, from, to, page, pageSize, ct)).Needs(Capabilities.FinanceRead);
        finance.MapGet("/invoices/{id:guid}", async (Guid id, ErpDbContext db, CancellationToken ct) =>
        {
            var invoice = Rules.Found(await db.Set<Invoice>().Where(x => x.Id == id).Select(x => new { x.Id, x.Number, x.Kind, x.PartnerId, x.OrderId, x.ReceiptId, x.Total, x.Status, x.Version, x.JournalId, x.DueDate,
                Outstanding = x.Total - db.Set<Allocation>().Where(a => a.InvoiceId == x.Id).Sum(a => a.Amount) - db.Set<CreditNote>().Where(c => c.InvoiceId == x.Id).Sum(c => c.Total) }).SingleOrDefaultAsync(ct));
            var lines = await db.Set<InvoiceLine>().Where(x => x.InvoiceId == id).Select(x => new { x.Id, x.ProductId, x.Quantity, x.UnitPrice, x.DemoTaxRate, x.Net, x.Tax }).ToArrayAsync(ct);
            return new { invoice, lines };
        }).Needs(Capabilities.FinanceRead);
        finance.MapGet("/payments/{id:guid}", async (Guid id, ErpDbContext db, CancellationToken ct) =>
        {
            var payment = Rules.Found(await db.Set<Payment>().Where(x => x.Id == id).Select(x => new { x.Id, x.PartnerId, x.CashAccountId, x.Amount, x.JournalId, x.CreatedAt }).SingleOrDefaultAsync(ct));
            var allocations = await db.Set<Allocation>().Where(x => x.PaymentId == id).Select(x => new { x.InvoiceId, x.Amount }).ToArrayAsync(ct);
            return new { payment, allocations, unallocated = payment.Amount - allocations.Sum(x => x.Amount) };
        }).Needs(Capabilities.FinanceRead);

        var production = api.MapGroup("").WithTags("Production");
        Command<RecipeInput, EntityResult>(production, "/recipes", "SaveRecipe", [Capabilities.Production], (c, _, h, ct) => Service<ProductionService>(h).RecipeAsync(c.Data, ct));
        Command<PlanInput, PlanResult>(production, "/production-orders", "PlanProduction", [Capabilities.Production], (c, _, h, ct) => Service<ProductionService>(h).PlanAsync(c.Data, ct));
        Command<CompletionInput, CompletionResult>(production, "/production-orders/{id:guid}/completion", "CompleteBatch", [Capabilities.Production], (c, _, h, ct) => Service<ProductionService>(h).CompleteAsync(Id(h), c.Data, c.RequestId, ct));
        production.MapGet("/recipes", (ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<Recipe>().OrderBy(x => x.ProductId).ThenBy(x => x.RecipeVersion).Select(x => new { x.Id, x.ProductId, x.RecipeVersion, x.LaborPerUnit, x.OverheadPerUnit, x.Active }), page, pageSize, ct)).Needs(Capabilities.Production, Capabilities.ProductionRead);
        production.MapGet("/production-orders", (ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<ProductionOrder>().OrderBy(x => x.Number).Select(x => new { x.Id, x.Number, x.BomId, x.WarehouseId, x.Planned, x.Accepted, x.Rejected, x.Status, x.TotalCost, x.Version, x.MovementId, x.JournalId, x.CreatedAt, x.RejectReason, x.WorkCenterId, x.PlannedStart, x.PlannedHours }), page, pageSize, ct)).Needs(Capabilities.Production, Capabilities.ProductionRead);
        Command<WorkCenterInput, WorkCenterDto>(production, "/work-centers", "SaveWorkCenter", [Capabilities.Production], (c, _, h, ct) => Service<ProductionService>(h).WorkCenterAsync(c.Data, ct));
        production.MapGet("/work-centers", (ErpDbContext db, CancellationToken ct) =>
            db.Set<WorkCenter>().AsNoTracking().OrderBy(x => x.Code).Select(x => new WorkCenterDto(x.Id, x.Code, x.Name, x.HoursPerDay, x.Active, x.Version)).ToArrayAsync(ct))
            .Needs(Capabilities.Production, Capabilities.ProductionRead).WithName("ListWorkCenters");
        Command<InspectionInput, InspectionDto>(production, "/quality-inspections", "RecordInspection", [Capabilities.Production, Capabilities.Receive], (c, a, h, ct) => Service<ProductionService>(h).InspectAsync(c.Data, a, ct));
        production.MapGet("/quality-inspections", (ErpDbContext db, CancellationToken ct) =>
            db.Set<QualityInspection>().AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(500)
                .Select(x => new InspectionDto(x.Id, x.ProductionOrderId, x.ReceiptId, x.Result, x.Note, x.CreatedAt, x.CreatedBy)).ToArrayAsync(ct))
            .Needs(Capabilities.Production, Capabilities.ProductionRead, Capabilities.Receive).WithName("ListInspections");
        production.MapGet("/production/requirements", (ProductionService service, Guid recipeId, Guid warehouseId, decimal quantity, CancellationToken ct) => service.RequirementsAsync(recipeId, warehouseId, quantity, ct)).Needs(Capabilities.Production, Capabilities.ProductionRead);
        production.MapGet("/recipes/{id:guid}", async (Guid id, ErpDbContext db, CancellationToken ct) =>
        {
            var recipe = Rules.Found(await db.Set<Recipe>().Where(x => x.Id == id).Select(x => new { x.Id, x.ProductId, x.RecipeVersion, x.LaborPerUnit, x.OverheadPerUnit, x.Active }).SingleOrDefaultAsync(ct));
            var components = await db.Set<RecipeComponent>().Where(x => x.BomId == id).Select(x => new { x.ComponentId, x.QuantityPerUnit }).ToArrayAsync(ct);
            return new { recipe, components };
        }).Needs(Capabilities.Production, Capabilities.ProductionRead);
        production.MapGet("/production/reports", (ErpDbContext db, ReportService report, Guid? batchId, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<ProductionConsumption>().Where(x => !batchId.HasValue || x.ProductionOrderId == batchId).OrderBy(x => x.ProductionOrderId).ThenBy(x => x.ProductId)
                .Select(x => new { x.ProductionOrderId, x.ProductId, x.PlannedQuantity, x.ActualQuantity, Variance = x.ActualQuantity - x.PlannedQuantity, x.MovementLineId }), page, pageSize, ct)).Needs(Capabilities.ProductionRead);

        var hr = api.MapGroup("").WithTags("Human Resources");
        Command<EmployeeInput, EntityResult>(hr, "/employees", "SaveEmployee", [Capabilities.Hr], (c, _, h, ct) => Service<HumanResourcesService>(h).EmployeeAsync(c.Data, ct));
        Command<EmployeeInput, EntityResult>(hr, "/employees/{id:guid}", "UpdateEmployee", [Capabilities.Hr], (c, _, h, ct) => Service<HumanResourcesService>(h).EmployeeAsync(c.Data with { Id = Id(h) }, ct), "PUT");
        Command<LeaveInput, LeaveDto>(hr, "/me/leave-requests", "RequestOwnLeave", [Capabilities.OwnLeave], (c, a, h, ct) => Service<HumanResourcesService>(h).RequestOwnAsync(c.Data, a, ct));
        Command<DecisionInput, LeaveDto>(hr, "/leave-requests/{id:guid}/decision", "DecideLeave", [Capabilities.Hr], (c, a, h, ct) => Service<HumanResourcesService>(h).DecideAsync(Id(h), c.Data, a.Id, ct));
        Command<TimeInput, EntityResult>(hr, "/time-entries", "ReviewTime", [Capabilities.Hr], (c, _, h, ct) => Service<HumanResourcesService>(h).TimeAsync(c.Data, ct));
        Command<PayrollInput, PayrollResult>(hr, "/payroll-drafts", "CalculatePayrollDraft", [Capabilities.Hr], (c, _, h, ct) => Service<HumanResourcesService>(h).PayrollAsync(c.Data, ct));
        hr.MapGet("/employees", (ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<Employee>().OrderBy(x => x.Code).Select(x => new EmployeeDto(x.Id, x.Code, x.UserId, x.Name, x.DemoBaseSalary, x.LeaveAllowance, x.Active, x.Version, x.Department, x.Title, x.HireDate)), page, pageSize, ct)).Needs(Capabilities.Hr);
        hr.MapGet("/me/leave-context", (HttpContext h, HumanResourcesService service, int year, CancellationToken ct) => service.LeaveContextAsync(OwnEmployee(h), year, ct)).Needs(Capabilities.OwnLeave);
        hr.MapGet("/me/leave-requests", (HttpContext h, ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
        {
            var employeeId = OwnEmployee(h);
            return report.PageAsync(db.Set<LeaveRequest>().Where(x => x.EmployeeId == employeeId).OrderByDescending(x => x.StartDate).ThenBy(x => x.Id)
                .Select(x => new LeaveDto(x.Id, x.EmployeeId, x.StartDate, x.EndDate, x.WorkingDays, x.Category, x.Status, x.Version)), page, pageSize, ct);
        }).Needs(Capabilities.OwnLeave);
        hr.MapGet("/leave-requests", (ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<LeaveRequest>().OrderBy(x => x.StartDate).ThenBy(x => x.Id).Select(x => new LeaveDto(x.Id, x.EmployeeId, x.StartDate, x.EndDate, x.WorkingDays, x.Category, x.Status, x.Version)), page, pageSize, ct)).Needs(Capabilities.Hr);
        hr.MapGet("/time-entries", (ErpDbContext db, ReportService report, Guid employeeId, DateOnly from, DateOnly to, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
        {
            Rules.Require(to >= from, "invalid_interval", "Use an ordered date interval.");
            return report.PageAsync(db.Set<TimeEntry>().Where(x => x.EmployeeId == employeeId && x.Day >= from && x.Day <= to).OrderBy(x => x.Day).ThenBy(x => x.Kind)
                .Select(x => new { x.Id, x.EmployeeId, x.Day, x.Kind, x.Hours, x.OvertimeRate, x.Reviewed, x.Version }), page, pageSize, ct);
        }).Needs(Capabilities.Hr);
        hr.MapGet("/payroll-drafts", (ErpDbContext db, ReportService report, Guid employeeId, string? period, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<PayrollDraft>().Where(x => x.EmployeeId == employeeId && (period == null || x.Period == period)).OrderBy(x => x.Period).ThenBy(x => x.Revision)
                .Select(x => new { x.Id, x.EmployeeId, x.Period, x.Revision, x.Base, x.Overtime, x.DemoDeductions, x.Gross, Net = x.Gross - x.DemoDeductions, Label = "Synthetic demo; not official payroll" }), page, pageSize, ct)).Needs(Capabilities.Hr);

        var energy = api.MapGroup("").WithTags("Sustainability");
        Command<ObservationInput, EntityResult>(energy, "/energy/observations", "RecordEnergy", [Capabilities.EnergyBatch, Capabilities.EnergyWarehouse], (c, a, h, ct) => Service<SustainabilityService>(h).ObservationAsync(c.Data, a, ct));
        Command<TransportInput, TransportResult>(energy, "/transport/legs", "RecordTransport", [Capabilities.EnergyWarehouse], (c, _, h, ct) => Service<SustainabilityService>(h).TransportAsync(c.Data, ct));
        Command<FactorInput, EntityResult>(energy, "/energy/factors", "SaveEnergyFactor", [Capabilities.EnergyBatch, Capabilities.EnergyWarehouse], (c, _, h, ct) => Service<SustainabilityService>(h).FactorAsync(c.Data, ct));
        energy.MapGet("/sustainability/indicators", (HttpContext h, ReportService report, DateTimeOffset from, DateTimeOffset to, Guid? productionOrderId, Guid? warehouseId, Guid? legId, Guid? deliveryId, Guid? receiptId, Guid? movementId, string? convertToUnit, CancellationToken ct) =>
            report.IndicatorsAsync(Actor(h), from, to, productionOrderId, warehouseId, legId, deliveryId, receiptId, movementId, convertToUnit, ct)).Needs(Capabilities.EnergyRead, Capabilities.EnergyBatch, Capabilities.EnergyWarehouse);
        energy.MapGet("/energy/observations/{id:guid}", async (Guid id, HttpContext h, ErpDbContext db, CancellationToken ct) =>
        {
            var source = Rules.Found(await db.Set<EnergyObservation>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct));
            Rules.Require(CanReadEnergySource(source.SourceMetadata, Actor(h).Permissions), "permission_denied", "Full source evidence requires access to every target scope.", 403);
            var allocations = await db.Set<EnergyAllocation>().Where(x => x.ObservationId == id).Select(x => new { x.ProductionOrderId, x.WarehouseId, x.LegId, x.Quantity, x.Basis }).ToArrayAsync(ct);
            return new { source.Id, source.Version, source.Carrier, source.Unit, source.Quantity, source.StartAt, source.EndAt, source.EvidenceStatus, source.SourceKey,
                source.SourceMetadata, source.FactorId, source.SupersedesId, Active = !await db.Set<EnergyObservation>().AnyAsync(x => x.SupersedesId == id, ct), allocations };
        }).Needs(Capabilities.EnergyRead, Capabilities.EnergyBatch, Capabilities.EnergyWarehouse);
        energy.MapGet("/energy/observations", async (HttpContext h, ErpDbContext db, TimeProvider time, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
        {
            Rules.Require(page > 0 && pageSize is > 0 and <= 100, "invalid_pagination", "Use a positive page and pageSize between 1 and 100.");
            // Scope metadata is JSON, so visibility uses the same in-memory rule as the detail route; the demo volume is small.
            var permissions = Actor(h).Permissions;
            var sources = await db.Set<EnergyObservation>().AsNoTracking().OrderByDescending(x => x.StartAt).ThenBy(x => x.Id)
                .Select(x => new { x.Id, x.Version, x.Carrier, x.Unit, x.Quantity, x.StartAt, x.EndAt, x.EvidenceStatus, x.SourceKey, x.SourceMetadata, x.FactorId, x.SupersedesId }).ToArrayAsync(ct);
            var visible = sources.Where(x => CanReadEnergySource(x.SourceMetadata, permissions)).ToArray();
            var pageItems = visible.Skip((page - 1) * pageSize).Take(pageSize).ToArray();
            var ids = pageItems.Select(x => x.Id).ToArray();
            var replaced = (await db.Set<EnergyObservation>().Where(x => x.SupersedesId != null && ids.Contains(x.SupersedesId.Value)).Select(x => x.SupersedesId!.Value).ToArrayAsync(ct)).ToHashSet();
            var allocations = (await db.Set<EnergyAllocation>().Where(x => ids.Contains(x.ObservationId))
                .Select(x => new { x.ObservationId, x.ProductionOrderId, x.WarehouseId, x.LegId, x.Quantity, x.Basis }).ToArrayAsync(ct)).ToLookup(x => x.ObservationId);
            var items = pageItems.Select(x => new { x.Id, x.Version, x.Carrier, x.Unit, x.Quantity, x.StartAt, x.EndAt, x.EvidenceStatus, x.SourceKey, x.SourceMetadata, x.FactorId, x.SupersedesId,
                Active = !replaced.Contains(x.Id), allocations = allocations[x.Id].Select(a => new { a.ProductionOrderId, a.WarehouseId, a.LegId, a.Quantity, a.Basis }).ToArray() }).ToArray();
            return new PageDto<object>(items, page, pageSize, visible.Length, time.GetUtcNow());
        }).Needs(Capabilities.EnergyRead, Capabilities.EnergyBatch, Capabilities.EnergyWarehouse).WithName("ListEnergyObservations");
        energy.MapGet("/energy/factors", (ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<EnergyFactor>().OrderBy(x => x.Carrier).ThenBy(x => x.FactorVersion).Select(x => new { x.Id, x.Carrier, x.FromUnit, x.ToUnit, x.Factor, x.Source, x.FactorVersion, x.ValidFrom, x.ValidTo }), page, pageSize, ct))
            .Needs(Capabilities.EnergyRead, Capabilities.EnergyBatch, Capabilities.EnergyWarehouse);

        // Recruitment: CVs are personal data, so every route needs hr.recruit and every CV read is audited.
        var recruitment = api.MapGroup("").WithTags("Recruitment");
        Command<JobPostingInput, JobPostingDto>(recruitment, "/job-postings", "SaveJobPosting", [Capabilities.Recruit], (c, _, h, ct) => Service<RecruitmentService>(h).SavePostingAsync(c.Data, ct));
        Command<JobPostingInput, JobPostingDto>(recruitment, "/job-postings/{id:guid}", "UpdateJobPosting", [Capabilities.Recruit], (c, _, h, ct) => Service<RecruitmentService>(h).SavePostingAsync(c.Data with { Id = Id(h) }, ct), "PUT");
        // The global 128 KB body limit stays; only CV upload allows a 2 MB file as base64 plus the JSON envelope.
        Command<ApplicationInput, ApplicationDto>(recruitment, "/job-postings/{id:guid}/applications", "AddApplication", [Capabilities.Recruit], (c, _, h, ct) => Service<RecruitmentService>(h).AddApplicationAsync(Id(h), c.Data, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(3 * 1024 * 1024));
        recruitment.MapGet("/job-postings", async (ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
        {
            var postings = await report.PageAsync(db.Set<JobPosting>().AsNoTracking().OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
                .Select(x => new { Posting = x, Applications = db.Set<JobApplication>().Count(a => a.PostingId == x.Id) }), page, pageSize, ct);
            return new PageDto<JobPostingDto>(postings.Items.Select(x => RecruitmentService.Dto(x.Posting, x.Applications)).ToArray(), postings.Page, postings.PageSize, postings.Total, postings.QueriedAtUtc);
        }).Needs(Capabilities.Recruit).WithName("ListJobPostings");
        recruitment.MapGet("/job-postings/{id:guid}", async (Guid id, ErpDbContext db, CancellationToken ct) =>
            RecruitmentService.Dto(Rules.Found(await db.Set<JobPosting>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)), await db.Set<JobApplication>().CountAsync(x => x.PostingId == id, ct)))
            .Needs(Capabilities.Recruit).WithName("GetJobPosting");
        recruitment.MapGet("/job-postings/{id:guid}/applications", (Guid id, ErpDbContext db, ReportService report, int page = 1, int pageSize = 100, CancellationToken ct = default) =>
            report.PageAsync(db.Set<JobApplication>().AsNoTracking().Where(x => x.PostingId == id).OrderByDescending(x => x.Score).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id)
                .Select(x => new ApplicationDto(x.Id, x.PostingId, x.CandidateName, x.Email, x.FileName, x.FileSize, x.ExtractionStatus, x.Status, x.Score, x.Version, x.CreatedAt, x.Band, x.Recommendation, x.DecisionNote, x.InterviewStart, x.InterviewEnd, x.InterviewLocation, x.MeetingUrl, x.InterviewScore, x.InterviewNote, x.AnonymizedAt)), page, pageSize, ct))
            .Needs(Capabilities.Recruit).WithName("ListApplications");
        Command<VersionInput, JobPostingDto>(recruitment, "/job-postings/{id:guid}/screen", "RescreenApplications", [Capabilities.Recruit], (c, _, h, ct) => Service<RecruitmentService>(h).RescreenAsync(Id(h), c.Data, ct));
        Command<InterviewInput, ApplicationDto>(recruitment, "/applications/{id:guid}/interview", "ScheduleInterview", [Capabilities.Recruit], (c, _, h, ct) => Service<RecruitmentService>(h).ScheduleInterviewAsync(Id(h), c.Data, ct));
        Command<ApplicationDecisionInput, ApplicationDto>(recruitment, "/applications/{id:guid}/decision", "DecideApplication", [Capabilities.Recruit], (c, _, h, ct) => Service<RecruitmentService>(h).DecideAsync(Id(h), c.Data, ct));
        Command<EvaluationInput, ApplicationDto>(recruitment, "/applications/{id:guid}/evaluation", "EvaluateInterview", [Capabilities.Recruit], (c, _, h, ct) => Service<RecruitmentService>(h).EvaluateAsync(Id(h), c.Data, ct));
        Command<RetentionInput, RetentionResult>(recruitment, "/applications/anonymize", "AnonymizeApplications", [Capabilities.Recruit], (c, _, h, ct) => Service<RecruitmentService>(h).AnonymizeAsync(c.Data, ct));
        Command<BulkDecisionInput, ApplicationDto[]>(recruitment, "/job-postings/{id:guid}/decisions", "DecideApplications", [Capabilities.Recruit], (c, _, h, ct) => Service<RecruitmentService>(h).DecideManyAsync(Id(h), c.Data, ct));
        recruitment.MapGet("/applications/{id:guid}", async (Guid id, HttpContext h, ErpDbContext db, RecruitmentService service, TimeProvider time, CancellationToken ct) =>
        {
            var application = Rules.Found(await db.Set<JobApplication>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct));
            await AuditReadAsync(db, Actor(h).Id, "ReadApplication", id, time, ct);
            return new ApplicationDetail(RecruitmentService.Dto(application), application.CvText, await service.LatestScreeningAsync(id, ct));
        }).Needs(Capabilities.Recruit).WithName("GetApplication");
        recruitment.MapGet("/applications/{id:guid}/file", async (Guid id, HttpContext h, ErpDbContext db, TimeProvider time, CancellationToken ct) =>
        {
            var application = Rules.Found(await db.Set<JobApplication>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct));
            Rules.Require(application.AnonymizedAt is null, "application_anonymized", "This application was anonymized; its file is no longer available.", 410);
            var file = await db.Set<ApplicationFile>().AsNoTracking().SingleAsync(x => x.ApplicationId == id, ct);
            await AuditReadAsync(db, Actor(h).Id, "DownloadApplicationFile", id, time, ct);
            h.Response.Headers.CacheControl = "no-store";
            return Results.File(file.Content, application.ContentType, application.FileName);
        }).Needs(Capabilities.Recruit).WithName("DownloadApplicationFile");

        // Integrations: what is configured, the message log, Google Sheets export and central bank rates.
        var integrations = api.MapGroup("").WithTags("Integrations");
        integrations.MapGet("/integrations/status", (IOptions<IntegrationOptions> options) => new
        {
            Email = options.Value.Smtp.Enabled, Google = options.Value.Google.Enabled, ChatWebhook = !string.IsNullOrWhiteSpace(options.Value.ChatWebhookUrl),
            options.Value.ExchangeRates, options.Value.WeeklyDigest,
        }).WithName("IntegrationStatus");
        integrations.MapGet("/integrations/messages", (ErpDbContext db, ReportService report, int page = 1, int pageSize = 50, CancellationToken ct = default) =>
            report.PageAsync(db.Set<OutboxMessage>().AsNoTracking().OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
                .Select(x => new { x.Id, x.Channel, x.Topic, x.Subject, Recipient = x.RecipientEmail != null ? "candidate" : x.RecipientCapability ?? "user", x.Status, x.Attempts, x.LastError, x.CreatedAt, x.SentAt }), page, pageSize, ct))
            .Needs(Capabilities.Audit).WithName("ListOutboxMessages");
        integrations.MapPost("/integrations/google-sheets", async (SheetExport input, GoogleClient google, CancellationToken ct) =>
        {
            Rules.Require(input.Rows is { Length: > 0 and <= 5001 } && input.Rows.All(r => r.Length <= 50), "invalid_sheet", "Send 1 to 5000 rows of at most 50 columns.");
            return new { Url = await google.CreateSheetAsync(Rules.Text(input.Title, 100), input.Rows, ct) };
        }).WithName("ExportToGoogleSheets").WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(4 * 1024 * 1024));
        integrations.MapGet("/exchange-rates", (ExchangeRateService rates, CancellationToken ct) => rates.GetAsync(ct)).WithName("ExchangeRates");

        // Fixed, typed AI tool surface. Reads re-check the current actor; writes only create proposals that the owner confirms separately.
        var ai = api.MapGroup("/ai").WithTags("AI Tools");
        ai.MapGet("/tools/stock", (IErpTools tools, Guid? productId, Guid? warehouseId, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            tools.GetAvailabilityAsync(productId, warehouseId, page, pageSize, ct)).WithName("AiGetAvailability");
        ai.MapGet("/tools/material-requirements", (IErpTools tools, Guid recipeId, Guid warehouseId, decimal quantity, CancellationToken ct) =>
            tools.GetMaterialRequirementsAsync(recipeId, warehouseId, quantity, ct)).WithName("AiGetMaterialRequirements");
        ai.MapGet("/tools/finance-summary", (IErpTools tools, CancellationToken ct) => tools.GetFinancialSummaryAsync(ct)).WithName("AiGetFinancialSummary");
        ai.MapGet("/tools/own-leave", (IErpTools tools, TimeProvider time, int? year, CancellationToken ct) =>
            tools.GetOwnLeaveContextAsync(year ?? time.GetUtcNow().Year, ct)).WithName("AiGetOwnLeaveContext");
        ai.MapGet("/tools/energy", (IErpTools tools, DateTimeOffset from, DateTimeOffset to, Guid? productionOrderId, Guid? warehouseId, Guid? legId, CancellationToken ct) =>
            tools.GetEnergyIndicatorsAsync(new EnergyScope(from, to, productionOrderId, warehouseId, legId), ct)).WithName("AiGetEnergyIndicators");
        ai.MapPost("/proposals/purchase-draft", (Command<PurchaseDraftProposalInput> command, IErpTools tools, CancellationToken ct) =>
            tools.ProposePurchaseDraftAsync(command, ct)).WithName("AiProposePurchaseDraft");
        ai.MapPost("/proposals/own-leave", (Command<LeaveInput> command, IErpTools tools, CancellationToken ct) =>
            tools.ProposeOwnLeaveAsync(command, ct)).WithName("AiProposeOwnLeave");
        ai.MapGet("/proposals", (HttpContext h, ErpDbContext db, ReportService report, string? status, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
        {
            var owner = Actor(h).Id;
            return report.PageAsync(db.Set<AiProposal>().AsNoTracking().Where(x => x.OwnerId == owner && (status == null || x.Status == status))
                .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
                .Select(x => new ProposalDto(x.Id, x.Action, x.Status, x.Payload, x.ExpiresAt, x.Version, x.ResultId, x.CreatedAt, x.DecidedAt)), page, pageSize, ct);
        }).WithName("AiListOwnProposals");
        // Confirmation is a separate authenticated call by the proposal owner; no client/model flag can stand in for it.
        ai.MapPost("/proposals/{id:guid}/confirm", async (VersionInput input, HttpContext h, IErpTools tools, ErpDbContext db, CancellationToken ct) =>
        {
            var id = Id(h); var owner = Actor(h).Id;
            var action = await db.Set<AiProposal>().AsNoTracking().Where(x => x.Id == id && x.OwnerId == owner).Select(x => x.Action).SingleOrDefaultAsync(ct);
            var reference = new ProposalReference(id, input.ExpectedVersion);
            Guid result = action switch
            {
                ErpTools.PurchaseDraftAction => (await tools.CreatePurchaseDraftAsync(reference, ct)).Id,
                ErpTools.OwnLeaveAction => (await tools.RequestOwnLeaveAsync(reference, ct)).Id,
                _ => throw new DomainException(404, "not_found", "The record was not found.")
            };
            var row = await db.Set<AiProposal>().AsNoTracking().SingleAsync(x => x.Id == id, ct);
            return ErpTools.Dto(row) with { ResultId = result };
        }).WithName("AiConfirmProposal");
        ai.MapPost("/proposals/{id:guid}/reject", (VersionInput input, HttpContext h, IErpTools tools, CancellationToken ct) =>
            tools.RejectProposalAsync(new ProposalReference(Id(h), input.ExpectedVersion), ct)).WithName("AiRejectProposal");

        var platform = api.MapGroup("").WithTags("Platform");
        platform.MapGet("/dashboard", (HttpContext h, ReportService report, CancellationToken ct) => report.DashboardAsync(Actor(h), ct));
        platform.MapGet("/audit", (ErpDbContext db, ReportService report, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
            report.PageAsync(db.Set<AuditEvent>().OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Id).Select(x => new { x.Id, x.ActorId, x.Operation, x.TargetType, x.TargetId, x.RequestId, x.Outcome, x.OccurredAt, Metadata = x.RedactedMetadata }), page, pageSize, ct)).Needs(Capabilities.Audit);

        // Local-only provider forwarding for Swagger; no ERP passwords or alternative identity store.
        if (app.Environment.IsDevelopment())
            app.MapPost("/api/development/token", (LoginInput input, IdentityService identityService, HttpContext h, CancellationToken ct) =>
            {
                Rules.Require(h.Connection.RemoteIpAddress is not null && System.Net.IPAddress.IsLoopback(h.Connection.RemoteIpAddress), "loopback_required", "This development sign-in route is loopback-only.", 403);
                h.Response.Headers.CacheControl = "no-store";
                return identityService.LoginAsync(input, ct);
            }).WithTags("Identity").WithName("LocalSupabaseSignIn").RequireRateLimiting("login");
    }

    /// <summary>Full evidence is visible with energy.read, or when the actor holds every scope type the source covers.</summary>
    public static bool CanReadEnergySource(string sourceMetadata, IReadOnlyCollection<string> permissions)
    {
        using var metadata = System.Text.Json.JsonDocument.Parse(sourceMetadata);
        var scope = metadata.RootElement.GetProperty("scope");
        var batch = scope.GetProperty("productionOrderIds").GetArrayLength() > 0;
        var operational = scope.GetProperty("warehouseIds").GetArrayLength() > 0 || scope.GetProperty("legIds").GetArrayLength() > 0;
        return permissions.Contains(Capabilities.EnergyRead) || (!batch || permissions.Contains(Capabilities.EnergyBatch)) && (!operational || permissions.Contains(Capabilities.EnergyWarehouse));
    }

    private static async Task AuditReadAsync(ErpDbContext db, Guid actorId, string operation, Guid targetId, TimeProvider time, CancellationToken ct)
    {
        db.Add(new AuditEvent { ActorId = actorId, Operation = operation, TargetType = "JobApplication", TargetId = targetId, Outcome = "Succeeded",
            OccurredAt = time.GetUtcNow(), RedactedMetadata = "{}", CreatedBy = actorId });
        await db.SaveChangesAsync(ct);
    }

    private static Guid OwnEmployee(HttpContext context) => Actor(context).EmployeeId ?? throw new DomainException(403, "employee_not_linked", "An active linked employee record is required.");
    private static void AuthorizeInput<T>(T input, ActorDto actor, bool routeHasId)
    {
        if (input is PartnerInput partner)
            Rules.Require(actor.Permissions.Contains(partner.Kind == "Customer" ? Capabilities.Sales : Capabilities.Purchase), "permission_denied", "Partner management is not permitted for this kind.", 403);
        if (input is OrderInput order)
        {
            var capability = order.Kind == "Sales" ? Capabilities.Sales : order.Id.HasValue || routeHasId ? Capabilities.Purchase : Capabilities.PurchaseDraft;
            Rules.Require(actor.Permissions.Contains(capability), "permission_denied", "Order management is not permitted for this kind/state.", 403);
        }
    }
    private static Task<EntityResult> SavePartner(Command<PartnerInput> command, ActorDto actor, HttpContext context, CancellationToken ct)
    {
        Rules.Require(actor.Permissions.Contains(command.Data.Kind == "Customer" ? Capabilities.Sales : Capabilities.Purchase), "permission_denied", "Partner management is not permitted for this kind.", 403);
        return Service<ReferenceService>(context).PartnerAsync(command.Data, ct);
    }
    private static Task<OrderDto> SaveOrder(Command<OrderInput> command, ActorDto actor, HttpContext context, CancellationToken ct)
    {
        var allowed = command.Data.Kind == "Sales" ? actor.Permissions.Contains(Capabilities.Sales)
            : command.Data.Id is null ? actor.Permissions.Contains(Capabilities.PurchaseDraft) : actor.Permissions.Contains(Capabilities.Purchase);
        Rules.Require(allowed, "permission_denied", "Order management is not permitted for this kind/state.", 403);
        return Service<CommerceService>(context).SaveAsync(command.Data, ct);
    }
}
