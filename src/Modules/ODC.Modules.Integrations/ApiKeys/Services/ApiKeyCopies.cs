using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Modules.Integrations.ApiKeys.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// Ends every API key of a master restored from a copy (the restore is recorded in the platform's trail as a whole).
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="time">The clock.</param>
internal sealed class ApiKeyCopies(MasterDbContext db, TimeProvider time) : ICredentialCopies
{
    /// <inheritdoc />
    public Task<int> EndAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        return db.ApiKeys
            .Where(static k => k.EndedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(static k => k.EndedAt, now).SetProperty(static k => k.EndReason, ApiKeyEnd.Restored), cancellationToken);
    }
}
