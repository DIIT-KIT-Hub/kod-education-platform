using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.Scim.Connections.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;

namespace ODC.Modules.Integrations.Scim.Connections.Services;

/// <summary>
/// Ends the token of every connection of a master restored from a copy: one replaced or revoked since the copy would work
/// again. The connections themselves stay, so an administrator gives each a new token and its people stay with it.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="time">The clock.</param>
internal sealed class ScimCopies(MasterDbContext db, TimeProvider time) : ICredentialCopies
{
    /// <inheritdoc />
    public Task<int> EndAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        return db.ScimConnections
            .Where(c => c.EndedAt == null && c.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(static c => c.ExpiresAt, now), cancellationToken);
    }
}
