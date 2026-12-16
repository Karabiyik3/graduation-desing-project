using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Erp.Api.Configuration;
using Erp.Api.Domain;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Identity;

public sealed class ActorAccess(ErpDbContext db, IHttpContextAccessor context, IOptions<ErpOptions> options)
{
    public Guid Subject
    {
        get
        {
            var subject = context.HttpContext?.User.FindFirstValue("sub");
            if (!Guid.TryParse(subject, out var id) || id == Guid.Empty)
                throw new DomainException(401, "authentication_required", "A valid user access token is required.");
            return id;
        }
    }

    public async Task<ActorDto> ResolveAsync(CancellationToken ct)
    {
        Rules.Require(options.Value.Enabled, "erp_not_initialized", "Configure and migrate the local ERP database first.", 503);
        var subject = Subject;
        var user = await db.Set<AppUser>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == subject && x.Active, ct);
        Rules.Require(user is not null, "account_inactive_or_unmapped", "The ERP account is inactive or unmapped.", 403);
        var roles = await (from ur in db.Set<UserRole>() join role in db.Set<Role>() on ur.RoleId equals role.Id where ur.UserId == subject select role.Name).ToArrayAsync(ct);
        var permissions = await (from ur in db.Set<UserRole>() join rp in db.Set<RolePermission>() on ur.RoleId equals rp.RoleId join p in db.Set<Permission>() on rp.PermissionId equals p.Id where ur.UserId == subject select p.Code).Distinct().ToArrayAsync(ct);
        var employee = await db.Set<Employee>().AsNoTracking().Where(x => x.UserId == subject && x.Active).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        return new(subject, user!.DisplayName, user.Version, roles, permissions, employee);
    }

    private static readonly string[] Privileged = [Capabilities.Users, Capabilities.Finance];

    public bool SessionHasMfa => context.HttpContext?.User.FindFirstValue("aal") == "aal2";
    public bool RequiresMfa(ActorDto actor) =>
        options.Value.RequireMfaForPrivilegedRoles && actor.Permissions.Any(Privileged.Contains);

    public async Task<ActorDto> RequireAsync(CancellationToken ct, params string[] anyOf)
    {
        var actor = await ResolveAsync(ct);
        Rules.Require(anyOf.Length == 0 || anyOf.Any(actor.Permissions.Contains), "permission_denied", "This operation is not permitted.", 403);
        if (anyOf.Length > 0 && RequiresMfa(actor))
            Rules.Require(SessionHasMfa, "mfa_required", "Turn on two-step verification and sign in with your code to use this area.", 403);
        return actor;
    }
}
