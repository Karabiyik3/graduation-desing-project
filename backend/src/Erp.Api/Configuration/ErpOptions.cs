using System.Text.RegularExpressions;
using Npgsql;
using Erp.Api.Domain;

namespace Erp.Api.Configuration;

public sealed class ErpOptions
{
    public bool Enabled { get; set; }
    public string RuntimeConnection { get; set; } = "";
    public string MigrationConnection { get; set; } = "";
    /// <summary>When true, administrators and accountants need a two-step (aal2) Supabase session for every protected endpoint except /me.</summary>
    public bool RequireMfaForPrivilegedRoles { get; set; }
}

public sealed class AuthOptions
{
    public string Issuer { get; set; } = "";
    public string Audience { get; set; } = "authenticated";
    public string JwksUrl { get; set; } = "";
    public string SigningSecret { get; set; } = "";
    public string PublishableKey { get; set; } = "";
    public string AdminKey { get; set; } = "";

    public static bool IsLoopback(Uri uri) => uri.IsLoopback && uri.Host is "localhost" or "127.0.0.1" or "[::1]";
    public void Validate(bool development)
    {
        Rules.Require(Uri.TryCreate(Issuer, UriKind.Absolute, out var issuer) &&
            (issuer.Scheme == "https" || development && IsLoopback(issuer)), "invalid_auth_configuration", "Auth issuer must use HTTPS or a development loopback address.", 503);
        Rules.Require(Audience == "authenticated", "invalid_auth_configuration", "The Auth audience must be authenticated.", 503);
        if (!string.IsNullOrEmpty(SigningSecret))
            Rules.Require(development && IsLoopback(issuer!) && System.Text.Encoding.UTF8.GetByteCount(SigningSecret) >= 32,
                "invalid_auth_configuration", "A legacy signing secret is allowed only for local development and must have at least 32 bytes.", 503);
        else
            Rules.Require(Uri.TryCreate(JwksUrl, UriKind.Absolute, out var jwks) && jwks.Authority == issuer!.Authority &&
                jwks.Scheme == issuer.Scheme && jwks.AbsolutePath == issuer.AbsolutePath.TrimEnd('/') + "/.well-known/jwks.json",
                "invalid_auth_configuration", "Configure the issuer's explicit trusted JWKS endpoint.", 503);
    }
}

public static class ConnectionRules
{
    internal static string? HostedProject(Uri? issuer)
    {
        if (issuer?.Scheme != "https" || !issuer.IsDefaultPort || issuer.AbsolutePath.TrimEnd('/') != "/auth/v1")
            return null;
        var match = Regex.Match(issuer.Host, @"^([a-z0-9]{20})\.supabase\.co$");
        return match.Success ? match.Groups[1].Value : null;
    }

    internal static bool IsSessionPooler(NpgsqlConnectionStringBuilder connection) =>
        connection.Port == 5432 && Regex.IsMatch(connection.Host ?? "", @"^aws-[0-9]+-[a-z0-9-]+\.pooler\.supabase\.com$");

    public static void ValidateRuntime(string connection, bool development, string? issuer = null)
    {
        NpgsqlConnectionStringBuilder parsed;
        try { parsed = new(connection); }
        catch (ArgumentException) { throw new DomainException(503, "invalid_database_configuration", "Configure the private ERP database connection."); }
        var project = Uri.TryCreate(issuer, UriKind.Absolute, out var uri) ? HostedProject(uri) : null;
        var isRuntime = IsSessionPooler(parsed) ? project is not null && parsed.Username == $"erp_runtime.{project}"
            : parsed.Username == "erp_runtime";
        Rules.Require(isRuntime && !string.IsNullOrWhiteSpace(parsed.Password),
            "invalid_database_configuration", "The API must use the dedicated erp_runtime account.", 503);
        var local = parsed.Host is "127.0.0.1" or "localhost" or "::1";
        Rules.Require(development && local || parsed.SslMode == SslMode.VerifyFull,
            "invalid_database_configuration", "Non-local database connections require certificate-verified TLS.", 503);
    }
}
