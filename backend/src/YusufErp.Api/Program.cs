using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.Options;
using YusufErp.Api.Configuration;
using YusufErp.Api.Platform;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);
// Environment variables and command-line settings retain priority over local files.
builder.Configuration.AddEnvironmentVariables();
builder.Configuration.AddCommandLine(args);

builder.Services.AddSingleton<IValidateOptions<ApiOptions>, ApiOptionsValidator>();
builder.Services.AddOptions<ApiOptions>()
    .BindConfiguration(ApiOptions.SectionName)
    .ValidateOnStart();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ApiProblems.Customize);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

var app = builder.Build();
app.UseMiddleware<CorrelationIdMiddleware>();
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

if (app.Environment.IsDevelopment())
    app.MapOpenApi();
app.MapPlatformEndpoints();

app.Run();

public partial class Program;
