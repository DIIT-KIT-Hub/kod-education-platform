using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.Scim.Connections.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Integrations.Scim.Connections.Persistence;

/// <summary>
/// The set of the provisioning connections in the master database.
/// </summary>
internal static class ScimData
{
    extension(MasterDbContext db)
    {
        /// <summary>
        /// Gets the provisioning connections.
        /// </summary>
        public DbSet<ScimConnection> ScimConnections => db.Set<ScimConnection>();
    }
}
