using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Erp.Api.Tests;

public sealed class AuthenticationTests
{
    private const string Key = "synthetic-test-signing-key-at-least-32-bytes-only-for-tests";
    private const string Issuer = "http://127.0.0.1:59999/auth/v1";

    [Theory]
    [InlineData("/api/v1/me")]
    [InlineData("/api/v1/products")]
    [InlineData("/api/v1/users")]
    [InlineData("/api/v1/inventory")]
    [InlineData("/api/v1/employees")]
    [InlineData("/api/v1/dashboard")]
    [InlineData("/api/v1/audit")]
    public async Task Business_routes_require_authentication(string path)
    {
        await using var app = Factory(); using var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("signature")]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("expired")]
    [InlineData("service-role")]
    [InlineData("subject")]
    public async Task Invalid_tokens_fail_before_business_access(string failure)
    {
        await using var app = Factory(); using var client = app.CreateClient();
        var key = failure == "signature" ? Key + "wrong" : Key;
        var token = Token(key, failure == "issuer" ? "http://127.0.0.1:59998/auth/v1" : Issuer,
            failure == "audience" ? "other" : "authenticated", failure == "service-role" ? "service_role" : "authenticated",
            failure == "subject" ? "not-a-user" : Guid.NewGuid().ToString(), failure == "expired");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain(token, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Valid_token_cannot_make_unconfigured_erp_claim_success()
    {
        await using var app = Factory(); using var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(Key, Issuer, "authenticated", "authenticated", Guid.NewGuid().ToString(), false));
        using var response = await client.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("erp_not_initialized", await response.Content.ReadAsStringAsync());
    }

    private static WebApplicationFactory<Program> Factory() => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        builder.UseEnvironment("Development").ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Erp:Enabled"] = "false", ["Auth:Issuer"] = Issuer, ["Auth:Audience"] = "authenticated", ["Auth:SigningSecret"] = Key
        })));

    internal static string Token(string key, string issuer, string audience, string role, string subject, bool expired, string? aal = null) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
        issuer, audience, aal is null ? [new Claim("sub", subject), new Claim("role", role)] : [new Claim("sub", subject), new Claim("role", role), new Claim("aal", aal)], DateTime.UtcNow.AddHours(-2),
        expired ? DateTime.UtcNow.AddHours(-1) : DateTime.UtcNow.AddMinutes(5), new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256)));
}
