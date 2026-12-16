using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using Erp.Api.Configuration;
using Erp.Api.Identity;
using Erp.Api.Knowledge;
using Erp.Api.Persistence;
using Erp.Api.Modules;
using System.Threading.RateLimiting;
using Erp.Api.Platform;

var configurationArgs = DatabaseMaintenance.ConfigurationArgs(args);
var builder = WebApplication.CreateBuilder(configurationArgs);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);
// Environment variables and command-line settings retain priority over local files.
builder.Configuration.AddEnvironmentVariables();
builder.Configuration.AddCommandLine(configurationArgs);

builder.Services.AddSingleton<IValidateOptions<ApiOptions>, ApiOptionsValidator>();
builder.Services.AddOptions<ApiOptions>()
    .BindConfiguration(ApiOptions.SectionName)
    .ValidateOnStart();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ApiProblems.Customize);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddOpenApi(options => options.AddDocumentTransformer<BearerDocumentTransformer>());
builder.Services.AddSingleton<IValidateOptions<ErpOptions>, ErpOptionsValidator>();
builder.Services.AddOptions<ErpOptions>().BindConfiguration("Erp").ValidateOnStart();
builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection("Auth"));
builder.Services.AddDbContext<ErpDbContext>((services, options) =>
{
    var erpOptions = services.GetRequiredService<IOptions<ErpOptions>>().Value;
    if (string.IsNullOrEmpty(erpOptions.RuntimeConnection)) options.UseNpgsql();
    else options.UseNpgsql(erpOptions.RuntimeConnection, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", "erp"));
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient("SupabaseAuth", client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddScoped<ActorAccess>();
builder.Services.AddScoped<CommandExecutor>();
builder.Services.AddScoped<IdentityService>();
builder.Services.AddScoped<ReferenceService>();
builder.Services.AddScoped<InventoryService>();
builder.Services.AddScoped<CommerceService>();
builder.Services.AddScoped<FinanceService>();
builder.Services.AddScoped<ProductionService>();
builder.Services.AddScoped<HumanResourcesService>();
builder.Services.AddScoped<SustainabilityService>();
builder.Services.AddScoped<ReportService>();
builder.Services.Configure<InsightOptions>(builder.Configuration.GetSection(InsightOptions.SectionName));
builder.Services.AddScoped<InsightService>();
builder.Services.AddScoped<AttachmentService>();
builder.Services.AddScoped<RecruitmentService>();
builder.Services.AddScoped<PurchaseRequestService>();
builder.Services.AddScoped<FileAttachmentService>();
builder.Services.Configure<IntegrationOptions>(builder.Configuration.GetSection(IntegrationOptions.SectionName));
builder.Services.AddScoped<Notifier>();
builder.Services.AddSingleton<IMailSender, SmtpMailSender>();
builder.Services.AddScoped<GoogleClient>();
builder.Services.AddScoped<ExchangeRateService>();
builder.Services.AddHttpClient("Google", client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient("Tcmb", client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHttpClient("Webhook", client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHostedService<OutboxWorker>();
builder.Services.AddSingleton<CvTextExtractor>();
builder.Services.AddScoped<ErpReadiness>();
builder.Services.AddScoped<Erp.Contracts.Erp.IErpTools, ErpTools>();
// S09 Knowledge and AI (Cem): document RAG, typed ERP tools for the assistant, indexing worker.
builder.Services.AddKnowledgeModule();
builder.Services.AddCors();
builder.Services.AddOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>().Configure<IOptions<ApiOptions>>((cors, configured) =>
    cors.AddPolicy("frontend", policy =>
    {
        if (configured.Value.AllowedOrigins.Length > 0) policy.WithOrigins(configured.Value.AllowedOrigins).AllowAnyHeader().AllowAnyMethod();
    }));
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 128 * 1024);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow);
builder.AddErpAuthentication();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

var app = builder.Build();
if (await DatabaseMaintenance.TryRunAsync(app, args)) return;
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<AuditOutcomeMiddleware>();
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // The handler emits sanitized diagnostics instead of logging arbitrary exception contents.
    SuppressDiagnosticsCallback = _ => true
});
app.UseStatusCodePages(context => ApiProblems.WriteAsync(context.HttpContext, new()
{
    Status = context.HttpContext.Response.StatusCode,
    Title = "The request could not be completed."
}));
app.UseCors("frontend");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "ERP API v1");
        options.DocumentTitle = "ERP API";
    });
}
app.MapPlatformEndpoints();
app.MapErpEndpoints();
app.MapKnowledgeEndpoints();
app.MapInsightEndpoints();
app.MapAttachmentEndpoints();

app.Run();

public partial class Program;
