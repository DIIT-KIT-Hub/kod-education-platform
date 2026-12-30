using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Access;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// A position that grants a permission: it counts in its unit and below, never everywhere (audit finding TEN-07). For the
/// work nobody is signed in for, so that there is no access scope to ask.
/// </summary>
/// <param name="UserId">The person.</param>
/// <param name="UnitId">The unit of the position.</param>
/// <param name="IsAdministrator">Whether it grants the permission only as the system administrator's, who holds every one.</param>
internal sealed record PermissionPosition(Guid UserId, Guid UnitId, bool IsAdministrator)
{
    /// <summary>
    /// Finds the positions that grant a permission: by their role, or by an individual grant, which applies to every position
    /// of the person. People who are blocked, or whom the permission was taken from, have none.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="catalog">The shared catalogs (the roles).</param>
    /// <param name="permission">The permission code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The positions, in the order of the people.</returns>
    public static async Task<IReadOnlyList<PermissionPosition>> FindAsync(OrganizationDbContext db, Catalog catalog, string permission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(catalog);
        var roles = await catalog.GetRolesAsync(cancellationToken);
        var personally = db.UserPermissionOverrides.Where(o => o.ClaimType == PermissionClaimTypes.Permission && o.ClaimValue == permission);
        var positions = await (await db.GetMembersWithAsync(catalog, permission, cancellationToken)).AsNoTracking()
            .SelectMany(static m => m.Positions)
            .OrderBy(static p => p.UserId)
            .Select(p => new { p.UserId, p.OrganizationUnitId, p.RoleId, IsPersonal = personally.Any(o => o.UserId == p.UserId) })
            .ToListAsync(cancellationToken);
        return
        [
            .. positions
                .Where(p => p.IsPersonal || (roles.GetValueOrDefault(p.RoleId) is { } role && role.Grants(permission)))
                .Select(p => new PermissionPosition(p.UserId, p.OrganizationUnitId, !p.IsPersonal && roles[p.RoleId].IsAdministrator)),
        ];
    }

    /// <summary>
    /// Whom to tell of something nobody in particular looks after any more: the people whose work it is, and the system
    /// administrators only when there is nobody else.
    /// </summary>
    /// <param name="positions">The positions that grant the permission there.</param>
    /// <param name="limit">The most people.</param>
    /// <returns>The people.</returns>
    public static IReadOnlyList<Guid> Choose(IReadOnlyCollection<PermissionPosition> positions, int limit)
    {
        ArgumentNullException.ThrowIfNull(positions);
        var working = positions.Where(static p => !p.IsAdministrator).Select(static p => p.UserId).Distinct().Take(limit).ToList();
        return working.Count > 0 ? working : [.. positions.Select(static p => p.UserId).Distinct().Take(limit)];
    }
}
