using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using YusufErp.Api.Configuration;

namespace YusufErp.Api.Identity;

public static class AuthRegistration
{
    public static void AddErpAuthentication(this WebApplicationBuilder builder)
    {
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            var auth = builder.Configuration.GetSection("Auth").Get<AuthOptions>() ?? new();
            var enabled = builder.Configuration.GetValue<bool>("Erp:Enabled");
            if (enabled) auth.Validate(builder.Environment.IsDevelopment());
            options.MapInboundClaims = false;
            options.IncludeErrorDetails = false;
            options.SaveToken = false;
            options.TokenValidationParameters = new()
            {
                ValidateIssuer = true, ValidIssuer = auth.Issuer,
                ValidateAudience = true, ValidAudience = auth.Audience,
                ValidateLifetime = true, RequireExpirationTime = true, RequireSignedTokens = true,
                ValidateIssuerSigningKey = true, ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = "sub", RoleClaimType = "role",
                ValidAlgorithms = string.IsNullOrEmpty(auth.SigningSecret) ? [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.EcdsaSha256] : [SecurityAlgorithms.HmacSha256]
            };
            if (!string.IsNullOrEmpty(auth.SigningSecret))
                options.TokenValidationParameters.IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(auth.SigningSecret));
            else if (enabled)
                options.ConfigurationManager = new ConfigurationManager<OpenIdConnectConfiguration>(auth.JwksUrl,
                    new JwksRetriever(), new HttpDocumentRetriever { RequireHttps = !builder.Environment.IsDevelopment() || !AuthOptions.IsLoopback(new Uri(auth.JwksUrl)) });
            options.Events = new()
            {
                OnTokenValidated = context =>
                {
                    if (context.Principal?.FindFirst("role")?.Value != "authenticated" ||
                        !Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var id) || id == Guid.Empty)
                        context.Fail("A managed user access token is required.");
                    return Task.CompletedTask;
                }
            };
        });
        builder.Services.AddAuthorization();
    }

    private sealed class JwksRetriever : IConfigurationRetriever<OpenIdConnectConfiguration>
    {
        public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(string address, IDocumentRetriever retriever, CancellationToken cancel)
        {
            var keys = new JsonWebKeySet(await retriever.GetDocumentAsync(address, cancel));
            var configuration = new OpenIdConnectConfiguration();
            foreach (var key in keys.GetSigningKeys()) configuration.SigningKeys.Add(key);
            return configuration;
        }
    }
}
