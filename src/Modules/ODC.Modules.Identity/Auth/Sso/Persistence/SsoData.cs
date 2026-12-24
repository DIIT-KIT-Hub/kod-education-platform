using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Identity.Auth.Sso.Persistence;

/// <summary>
/// The sets of the sign-in providers in the master database.
/// </summary>
internal static class SsoData
{
    extension(MasterDbContext db)
    {
        /// <summary>
        /// Gets the sign-in providers.
        /// </summary>
        public DbSet<IdentityProvider> IdentityProviders => db.Set<IdentityProvider>();
    }
}
