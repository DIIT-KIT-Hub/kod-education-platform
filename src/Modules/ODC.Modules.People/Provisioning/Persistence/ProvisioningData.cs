using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Provisioning.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.People.Provisioning.Persistence;

/// <summary>
/// The set of the marks of provisioned accounts in the master database.
/// </summary>
internal static class ProvisioningData
{
    extension(MasterDbContext db)
    {
        /// <summary>
        /// Gets the marks of the accounts created by a connection.
        /// </summary>
        public DbSet<ProvisionedAccount> ProvisionedAccounts => db.Set<ProvisionedAccount>();
    }
}
