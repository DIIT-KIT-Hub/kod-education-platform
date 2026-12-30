using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Identity;

namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// Compares what people hold in the current organization with what whoever manages them holds: nobody decides for a person
/// with more rights than their own.
/// </summary>
/// <param name="db">The organization's database (positions, individual permissions).</param>
/// <param name="catalog">The shared catalogs (what a role grants).</param>
/// <param name="permissions">Resolves effective permissions.</param>
/// <param name="currentUser">Who manages.</param>
/// <param name="accessScope">Where the permissions of whoever manages count.</param>
public sealed class AccountPowers(OrganizationDbContext db, Catalog catalog, IPermissionResolver permissions, ICurrentUser currentUser, IAccessScope accessScope)
{
    /// <summary>
    /// The accounts among the given ones that hold more in this database than the administrator: a permission the
    /// administrator lacks altogether, or one a position in the scope grants and the administrator does not hold in the
    /// organization of that position. Nested organizations share a database, and what a person holds in one of them says
    /// nothing about another (audit finding TEN-07): an HR specialist of an organization who also heads its subsidiary
    /// is no equal of the organization's head (review R2-C01). A platform-wide permission follows the person, so it is
    /// compared without a place, and so are the positions outside the scope, which the administrator does not change (an
    /// account is changed as a whole only when the scope covers all of them). One's own account is never beyond oneself.
    /// The same reads run whichever accounts are given.
    /// </summary>
    /// <param name="ids">The accounts.</param>
    /// <param name="scope">The administration scope of the operation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The accounts the administrator may not manage.</returns>
    public async Task<IReadOnlySet<Guid>> FindHoldingMoreAsync(IReadOnlyCollection<Guid> ids, AdministrationScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(scope);
        var wanted = ids.Distinct().ToList();
        var effective = await permissions.GetEffectivePermissionsAsync(wanted, cancellationToken);
        var positions = await db.StaffPositions.AsNoTracking()
            .Where(p => wanted.Contains(p.UserId))
            .Select(static p => new { p.UserId, p.OrganizationUnitId, p.RoleId })
            .ToListAsync(cancellationToken);
        var grants = await db.UserPermissionOverrides.AsNoTracking()
            .Where(o => wanted.Contains(o.UserId) && o.ClaimType == PermissionClaimTypes.Permission)
            .Select(static o => new { o.UserId, o.ClaimValue })
            .ToListAsync(cancellationToken);
        var granted = grants.ToLookup(static o => o.UserId, static o => o.ClaimValue);
        var roles = await catalog.GetRolesAsync(cancellationToken);

        var beyond = wanted.Where(id => effective.TryGetValue(id, out var theirs) && !theirs.All(currentUser.Has)).ToHashSet();
        foreach (var position in positions.Where(p => scope.Contains(p.OrganizationUnitId)))
        {
            if (beyond.Contains(position.UserId) || !effective.TryGetValue(position.UserId, out var theirs))
            {
                continue;
            }

            // An individual grant is tied to no position: it applies to each of them, as in the administrator's own scopes.
            var role = roles.GetValueOrDefault(position.RoleId);
            foreach (var permission in theirs.Where(p => !OrganizationPermissions.PlatformWide.Contains(p) && (role?.Grants(p) == true || granted[position.UserId].Contains(p))))
            {
                if (!(await accessScope.GetAdministrationScopeAsync(permission, cancellationToken)).Contains(position.OrganizationUnitId))
                {
                    beyond.Add(position.UserId);
                    break;
                }
            }
        }

        if (currentUser.Id is { } own)
        {
            beyond.Remove(own);
        }

        return beyond;
    }
}
