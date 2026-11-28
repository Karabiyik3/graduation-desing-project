using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Erp.Api.Configuration;
using Erp.Api.Domain;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Identity;

public sealed class IdentityService(ErpDbContext db, IHttpClientFactory clients, IOptions<AuthOptions> options)
{
    public async Task VerifySubjectAsync(Guid subject, CancellationToken ct)
    {
        Rules.Require(subject != Guid.Empty, "invalid_auth_subject", "An existing managed Auth subject is required.");
        Rules.Require(!string.IsNullOrEmpty(options.Value.AdminKey), "auth_admin_unavailable", "Configure the server-side local Auth administration key.", 503);
        using var request = new HttpRequestMessage(HttpMethod.Get, options.Value.Issuer.TrimEnd('/') + "/admin/users/" + subject);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.AdminKey);
        request.Headers.Add("apikey", options.Value.AdminKey);
        try
        {
            using var response = await clients.CreateClient("SupabaseAuth").SendAsync(request, ct);
            Rules.Require(response.StatusCode != System.Net.HttpStatusCode.NotFound, "auth_subject_not_found", "The managed Auth identity does not exist.");
            Rules.Require(response.IsSuccessStatusCode, "auth_provider_unavailable", "The managed identity could not be verified.", 503);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            Rules.Require(document.RootElement.GetProperty("id").GetGuid() == subject, "auth_subject_mismatch", "The managed identity did not match.", 503);
        }
        catch (HttpRequestException) { throw new DomainException(503, "auth_provider_unavailable", "The managed Auth provider is unavailable."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new DomainException(503, "auth_provider_unavailable", "The managed Auth provider timed out."); }
    }

    /// <summary>Best effort: user e-mail addresses from managed Auth for administrators. Empty when Auth administration is unavailable.</summary>
    public async Task<IReadOnlyDictionary<Guid, string>> EmailsAsync(CancellationToken ct)
    {
        var emails = new Dictionary<Guid, string>();
        if (string.IsNullOrEmpty(options.Value.AdminKey)) return emails;
        using var request = new HttpRequestMessage(HttpMethod.Get, options.Value.Issuer.TrimEnd('/') + "/admin/users?page=1&per_page=1000");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.AdminKey);
        request.Headers.Add("apikey", options.Value.AdminKey);
        try
        {
            using var response = await clients.CreateClient("SupabaseAuth").SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return emails;
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            foreach (var user in document.RootElement.GetProperty("users").EnumerateArray())
                if (user.TryGetProperty("email", out var email) && email.ValueKind == JsonValueKind.String && Guid.TryParse(user.GetProperty("id").GetString(), out var id))
                    emails[id] = email.GetString()!;
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException) { /* E-mail is optional display data. */ }
        return emails;
    }

    public async Task<EntityResult> ProvisionAsync(UserInput input, CancellationToken ct)
    {
        Rules.Require(!await db.Set<AppUser>().AnyAsync(x => x.Id == input.AuthSubject, ct), "identity_already_mapped", "This Auth subject already has an ERP account.", 409);
        var roles = await ValidateRolesAsync(input.Roles, ct);
        var user = new AppUser { Id = input.AuthSubject, DisplayName = Rules.Text(input.DisplayName), Active = true };
        db.Add(user); db.AddRange(roles.Select(role => new UserRole { UserId = user.Id, RoleId = role.Id }));
        await db.SaveChangesAsync(ct); return new(user.Id, user.Version);
    }

    public async Task<EntityResult> RolesAsync(Guid id, RolesInput input, CancellationToken ct)
    {
        await db.LockAsync<AppUser>([id], ct);
        var user = Rules.Found(await db.Set<AppUser>().FindAsync([id], ct)); Rules.Version(user.Version, input.ExpectedVersion);
        var roles = await ValidateRolesAsync(input.Roles, ct);
        if (!input.Active || roles.All(x => x.Name != "Administrator"))
        {
            var anotherAdmin = await (from ur in db.Set<UserRole>() join role in db.Set<Role>() on ur.RoleId equals role.Id join u in db.Set<AppUser>() on ur.UserId equals u.Id
                where u.Active && u.Id != id && role.Name == "Administrator" select u.Id).AnyAsync(ct);
            Rules.Require(anotherAdmin, "last_administrator", "At least one active administrator must remain.", 409);
        }
        var existing = await db.Set<UserRole>().Where(x => x.UserId == id).ToArrayAsync(ct);
        db.RemoveRange(existing.Where(x => roles.All(r => r.Id != x.RoleId)));
        db.AddRange(roles.Where(x => existing.All(e => e.RoleId != x.Id)).Select(x => new UserRole { UserId = id, RoleId = x.Id }));
        user.Active = input.Active; user.Version++;
        await db.SaveChangesAsync(ct); return new(user.Id, user.Version);
    }

    private async Task<Role[]> ValidateRolesAsync(string[] names, CancellationToken ct)
    {
        Rules.Require(names is { Length: <= 9 }, "invalid_roles", "Use at most nine known role names."); Rules.Distinct(names);
        var roles = await db.Set<Role>().Where(x => names.Contains(x.Name)).ToArrayAsync(ct);
        Rules.Require(roles.Length == names.Length, "unknown_role", "One or more role names are unknown."); return roles;
    }

    public async Task<TokenResult> LoginAsync(LoginInput input, CancellationToken ct)
    {
        Rules.Text(input.Email, 160); Rules.Text(input.Password, 500);
        Rules.Require(!string.IsNullOrEmpty(options.Value.PublishableKey), "auth_not_configured", "Configure local Auth before signing in.", 503);
        using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.Issuer.TrimEnd('/') + "/token?grant_type=password")
        { Content = JsonContent.Create(new { email = input.Email, password = input.Password }) };
        request.Headers.Add("apikey", options.Value.PublishableKey);
        try
        {
            using var response = await clients.CreateClient("SupabaseAuth").SendAsync(request, ct);
            Rules.Require(response.IsSuccessStatusCode, response.StatusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Unauthorized ? "invalid_credentials" : "auth_provider_unavailable",
                "Sign-in could not be completed.", response.StatusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Unauthorized ? 401 : 503);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return new(json.RootElement.GetProperty("access_token").GetString()!, json.RootElement.GetProperty("expires_in").GetInt64(), "Bearer");
        }
        catch (HttpRequestException) { throw new DomainException(503, "auth_provider_unavailable", "The managed Auth provider is unavailable."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new DomainException(503, "auth_provider_unavailable", "The managed Auth provider timed out."); }
    }
}
