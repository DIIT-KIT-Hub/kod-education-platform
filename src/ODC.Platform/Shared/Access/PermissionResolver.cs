using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Access;

namespace ODC.Platform.Shared.Access;

/// <summary>
/// Default <see cref="IPermissionResolver"/>: the roles of the person's positions in the organization's database, looked
/// up in the master database's catalog, plus the individual adjustments.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs.</param>
internal sealed class PermissionResolver(OrganizationDbContext db, Catalog catalog) : IPermissionResolver
{
    /// <inheritdoc />
    public async Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(Guid userId, CancellationToken cancellationToken)
        => (await GetEffectivePermissionsAsync([userId], cancellationToken))[userId];

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, IReadOnlySet<string>>> GetEffectivePermissionsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var ids = userIds.Distinct().ToList();
        var positions = await db.StaffPositions
            .AsNoTracking()
            .Where(p => ids.Contains(p.UserId))
            .Select(static p => new { p.UserId, p.RoleId })
            .Distinct()
            .ToListAsync(cancellationToken);
        var overrides = await db.UserPermissionOverrides
            .AsNoTracking()
            .Where(o => ids.Contains(o.UserId))
            .Select(static o => new { o.UserId, o.ClaimType, o.ClaimValue })
            .ToListAsync(cancellationToken);
        var catalogRoles = await catalog.GetRolesAsync(cancellationToken);
        var rolesOf = positions.ToLookup(static p => p.UserId, static p => p.RoleId);
        var overridesOf = overrides.ToLookup(static o => o.UserId);

        var result = new Dictionary<Guid, IReadOnlySet<string>>();
        foreach (var id in ids)
        {
            var roles = rolesOf[id].Select(role => catalogRoles.GetValueOrDefault(role)).OfType<CatalogRole>().ToList();
            if (roles.Exists(static r => r.IsAdministrator))
            {
                result[id] = Permissions.Codes;
                continue;
            }

            var effective = roles.SelectMany(static r => r.Permissions).ToHashSet(StringComparer.Ordinal);
            effective.UnionWith(overridesOf[id].Where(static o => o.ClaimType == PermissionClaimTypes.Permission).Select(static o => o.ClaimValue));
            effective.ExceptWith(overridesOf[id].Where(static o => o.ClaimType == PermissionClaimTypes.DeniedPermission).Select(static o => o.ClaimValue));
            effective.IntersectWith(Permissions.Codes);
            result[id] = effective;
        }

        return result;
    }
}
