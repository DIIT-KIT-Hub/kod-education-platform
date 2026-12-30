using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Roles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Roles.Commands.UpdateRole;

/// <summary>
/// Validates the name and saves the role.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="cache">The cache of permissions per organization.</param>
/// <param name="across">Reads every organization (the holders of the role).</param>
/// <param name="identity">The identity store (ends the sessions of holders).</param>
/// <param name="administrators">The rule that somebody can always administer the platform.</param>
internal sealed class UpdateRoleHandler(
    MasterDbContext db,
    IAuditLogger audit,
    AccessCache cache,
    IAcrossOrganizations across,
    IIdentityService identity,
    PlatformAdministrators administrators) : IRequestHandler<UpdateRoleCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateRoleCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var data = request.Role;
        var role = await db.Roles.Include(static r => r.Permissions).FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken);
        if (role is null)
        {
            return RoleRules.NotFound();
        }

        if (Revisions.IsStale(request.Revision, role.Revision))
        {
            return Error.Concurrency();
        }

        if (await RoleRules.IsNameTakenAsync(db, data.Name, request.Id, cancellationToken))
        {
            return RoleRules.NameTaken(data.Name);
        }

        var before = role.Permissions.Select(static p => p.ClaimValue).OfType<string>().ToHashSet(StringComparer.Ordinal);

        // A role that administers the platform and will no more: somebody else must still do (audit finding TEN-03).
        var strips = !role.IsAdministrator && before.Contains(Permissions.Administration.AllOrganizations) && !data.Permissions.Contains(Permissions.Administration.AllOrganizations);
        await using var hold = strips ? await administrators.HoldAsync(cancellationToken) : null;
        if (strips && hold is null)
        {
            return PlatformAdministrators.Busy();
        }

        if (hold is not null && await hold.CheckAsync(new AdministratorsChange { StrippedRole = role.Id }, cancellationToken) is { IsSuccess: false } last)
        {
            return last;
        }

        var saved = await DomainErrors.RunGuardedAsync(async () =>
        {
            role.Update(data.Name, data.Description, data.IsLeadership!.Value);
            role.SetPermissions(data.Permissions);
            audit.Add(AuditActions.RoleChanged, nameof(Role), role.Id.ToString(), $"Змінено роль «{role.Name}»: {string.Join(", ", role.Permissions.Select(static p => p.ClaimValue))}");
            if (await RoleRules.SaveAsync(db, role, cancellationToken) is { } taken)
            {
                return taken;
            }

            return Result.Success();
        });
        if (!saved.IsSuccess)
        {
            return saved;
        }

        cache.Changed();
        before.ExceptWith(role.Permissions.Select(static p => p.ClaimValue).OfType<string>());
        if (before.Overlaps(OrganizationPermissions.PlatformWide))
        {
            await EndHolderSessionsAsync(role.Id, cancellationToken);
        }

        return saved;
    }

    /// <summary>
    /// Ends the sessions of everyone holding the role anywhere: a platform-wide permission they lost would stay in
    /// their access tokens otherwise.
    /// </summary>
    /// <param name="roleId">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task EndHolderSessionsAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var holders = (await across.ReadEveryAsync(
                organization => organization.StaffPositions.AsNoTracking().Where(p => p.RoleId == roleId).Select(static p => p.UserId).Distinct().ToListAsync(cancellationToken),
                cancellationToken))
            .SelectMany(static p => p.Value)
            .Distinct()
            .ToList();
        foreach (var user in await db.Users.Where(u => holders.Contains(u.Id)).ToListAsync(cancellationToken))
        {
            await identity.InvalidateSessionsAsync(user);
        }
    }
}
