using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;
using YusufErp.Api.Platform;

namespace YusufErp.Api.Tests;

public sealed class PlatformTests
{
    [Fact]
    public async Task Liveness_returns_process_status_and_utc_timestamp()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await ReadJson(response);
        Assert.Equal("live", json.GetProperty("status").GetString());
        Assert.Equal(TimeSpan.Zero, json.GetProperty("checkedAtUtc").GetDateTimeOffset().Offset);
        Assert.True(Guid.TryParseExact(response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single(), "D", out _));
    }

    [Fact]
    public async Task Supplied_correlation_id_matches_response_header_and_problem_body()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var id = Guid.NewGuid().ToString("D");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/not-present");
        request.Headers.Add(CorrelationIdMiddleware.HeaderName, id);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = await ReadJson(response);
        Assert.Equal("not_found", json.GetProperty("code").GetString());
        Assert.Equal(id, json.GetProperty("correlationId").GetString());
        Assert.Equal(id, response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single());
    }

    [Theory]
    [InlineData("untrusted text")]
    [InlineData("012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789")]
    public async Task Malformed_correlation_ids_are_replaced(string supplied)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(CorrelationIdMiddleware.HeaderName, supplied);
        using var response = await client.GetAsync("/health/live");
        var returned = response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single();
        Assert.NotEqual(supplied, returned);
        Assert.True(Guid.TryParseExact(returned, "D", out _));
    }

    [Fact]
    public async Task Readiness_does_not_claim_unimplemented_erp_dependencies_are_ready()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var json = await ReadJson(response);
        Assert.Equal("erp_not_initialized", json.GetProperty("code").GetString());
        Assert.True(json.TryGetProperty("correlationId", out _));
    }

    [Fact]
    public async Task Unsupported_accept_header_still_receives_a_safe_structured_error()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Accept", "text/html");
        using var response = await client.GetAsync("/missing");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = await ReadJson(response);
        Assert.Equal("not_found", json.GetProperty("code").GetString());
        Assert.True(json.TryGetProperty("correlationId", out _));
    }

    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task OpenApi_is_only_available_in_development(string environment, HttpStatusCode expected)
    {
        await using var factory = CreateFactory(environment);
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            var json = await ReadJson(response);
            Assert.True(json.GetProperty("paths").TryGetProperty("/health/live", out _));
            Assert.False(json.GetProperty("paths").TryGetProperty("/api/products", out _));
        }
    }

    [Fact]
    public void Missing_required_configuration_prevents_startup_with_safe_message()
    {
        using var factory = CreateFactory().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { ["Api:ServiceName"] = "" })));
        var error = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("Api:ServiceName is required", error.Message);
    }

    [Fact]
    public async Task Cors_allows_only_the_explicitly_configured_frontend_origin()
    {
        await using var factory = CreateFactory().WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Api:AllowedOrigins:0"] = "http://127.0.0.1:3001" })));
        using var client = factory.CreateClient();
        foreach (var allowed in new[] { true, false })
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/products");
            request.Headers.Add("Origin", allowed ? "http://127.0.0.1:3001" : "https://untrusted.example.invalid");
            request.Headers.Add("Access-Control-Request-Method", "GET");
            request.Headers.Add("Access-Control-Request-Headers", "authorization");
            using var response = await client.SendAsync(request);
            Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
            Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
        }
    }

    [Theory]
    [InlineData("Development", "/swagger", HttpStatusCode.OK)]
    [InlineData("Development", "/swagger/swagger-ui-bundle.js", HttpStatusCode.OK)]
    [InlineData("Production", "/swagger", HttpStatusCode.NotFound)]
    [InlineData("Production", "/swagger/swagger-ui-bundle.js", HttpStatusCode.NotFound)]
    public async Task Swagger_ui_and_bundled_assets_are_only_available_in_development(
        string environment, string path, HttpStatusCode expected)
    {
        await using var factory = CreateFactory(environment);
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.Equal(expected, response.StatusCode);

        if (environment == "Development" && path == "/swagger")
        {
            Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
            Assert.Contains("Yusuf ERP API", await response.Content.ReadAsStringAsync());
        }
    }

    [Theory]
    [InlineData("/__test/unexpected", HttpStatusCode.InternalServerError, "unexpected_error")]
    [InlineData("/__test/malformed", HttpStatusCode.BadRequest, "invalid_request")]
    public async Task Exception_responses_are_sanitized_and_keep_correlation_id(
        string path, HttpStatusCode expected, string code)
    {
        await using var factory = CreateFactory().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, FailureFilter>()));
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.Equal(expected, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("SECRET_SENTINEL", text);
        Assert.DoesNotContain("stackTrace", text);
        var json = JsonDocument.Parse(text).RootElement;
        Assert.Equal(code, json.GetProperty("code").GetString());
        Assert.Equal(response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single(),
            json.GetProperty("correlationId").GetString());
    }

    private static WebApplicationFactory<Program> CreateFactory(string environment = "Development") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseEnvironment(environment).ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?> { ["Erp:Enabled"] = "false" })));

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    private sealed class FailureFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Use((HttpContext context, RequestDelegate nextMiddleware) => context.Request.Path.Value switch
            {
                "/__test/unexpected" => throw new InvalidOperationException("SECRET_SENTINEL"),
                "/__test/malformed" => throw new BadHttpRequestException("SECRET_SENTINEL"),
                _ => nextMiddleware(context)
            });
        };
    }
}
