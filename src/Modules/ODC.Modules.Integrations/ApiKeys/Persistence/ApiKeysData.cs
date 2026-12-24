using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Integrations.ApiKeys.Persistence;

/// <summary>
/// The set of the API keys in the master database.
/// </summary>
internal static class ApiKeysData
{
    extension(MasterDbContext db)
    {
        /// <summary>
        /// Gets the personal API keys.
        /// </summary>
        public DbSet<ApiKey> ApiKeys => db.Set<ApiKey>();
    }
}
