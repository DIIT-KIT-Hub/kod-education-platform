using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.Scim.Connections.Persistence;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;

namespace ODC.Modules.Integrations.Scim.Protocol.Services;

/// <summary>
/// Reads what a connection may give, in its own organization alone.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="organization">The organization of the unit of work.</param>
/// <param name="time">The clock.</param>
internal sealed class ScimSources(MasterDbContext db, OrganizationContext organization, TimeProvider time)
{
    /// <summary>
    /// Finds a connection in force.
    /// </summary>
    /// <param name="connectionId">The connection the request was authenticated with.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The source, or <see langword="null"/> when it does not work here now.</returns>
    public async Task<ProvisioningSourceDto?> FindAsync(Guid connectionId, CancellationToken cancellationToken)
    {
        var (here, now) = (organization.Require().Id, time.GetUtcNow());
        var all = await db.ScimConnections.AsNoTracking()
            .Where(c => c.OrganizationId == here && (c.Id == connectionId || c.EndedAt != null))
            .Select(static c => new { c.Id, c.Name, c.OrganizationUnitId, c.RoleId, c.ExpiresAt, c.EndedAt })
            .ToListAsync(cancellationToken);
        return all.Find(c => c.Id == connectionId) is { EndedAt: null } own && own.ExpiresAt > now
            ? new ProvisioningSourceDto(own.Id, own.Name, own.OrganizationUnitId, own.RoleId, [.. all.Where(static c => c.EndedAt is not null).Select(static c => c.Id)])
            : null;
    }
}
