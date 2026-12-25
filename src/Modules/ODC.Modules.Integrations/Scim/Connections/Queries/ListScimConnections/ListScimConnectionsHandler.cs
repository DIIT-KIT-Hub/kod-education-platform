using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Integrations.Scim.Connections.Queries.ListScimConnections;

/// <summary>
/// Reads the connections with the names of their units, roles and authors. The revoked ones stay at the end: their people do.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="organization">The organization's database.</param>
/// <param name="catalog">The roles.</param>
/// <param name="issuing">Which connections the administrator sees.</param>
internal sealed class ListScimConnectionsHandler(MasterDbContext db, OrganizationDbContext organization, Catalog catalog, ScimIssuing issuing)
    : IRequestHandler<ListScimConnectionsQuery, IReadOnlyList<ScimConnectionDto>>
{
    /// <summary>
    /// The most connections shown.
    /// </summary>
    private const int MaxShown = 100;

    /// <inheritdoc />
    public async Task<IReadOnlyList<ScimConnectionDto>> HandleAsync(ListScimConnectionsQuery request, CancellationToken cancellationToken)
    {
        var rows = await (await issuing.FindAsync(cancellationToken)).AsNoTracking()
            .OrderBy(static c => c.EndedAt != null)
            .ThenByDescending(static c => c.CreatedAt)
            .ThenBy(static c => c.Id)
            .Take(MaxShown)
            .ToListAsync(cancellationToken);
        var authors = rows.Select(static c => c.CreatedById).OfType<Guid>().Distinct().ToList();
        var people = await db.Users.AsNoTracking().Where(u => authors.Contains(u.Id)).ToDictionaryAsync(static u => u.Id, static u => u.FullName, cancellationToken);
        var ids = rows.Select(static c => c.OrganizationUnitId).Distinct().ToList();
        var units = await organization.OrganizationUnits.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(static u => u.Id, static u => u.Name, cancellationToken);
        var roles = await catalog.GetRolesAsync(cancellationToken);
        return rows.ConvertAll(c => new ScimConnectionDto(
            c.Id,
            c.Name,
            ScimToken.ShowBeginning(c.Id),
            units.GetValueOrDefault(c.OrganizationUnitId, string.Empty),
            StoredText.Display(roles.GetValueOrDefault(c.RoleId)?.Name) ?? string.Empty,
            c.CreatedById is { } author ? people.GetValueOrDefault(author) : null,
            c.CreatedAt,
            c.ExpiresAt,
            c.LastUsedAt,
            c.EndedAt));
    }
}
