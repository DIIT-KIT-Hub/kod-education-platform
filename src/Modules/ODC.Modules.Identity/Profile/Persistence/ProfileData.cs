using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Profile.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Identity.Profile.Persistence;

/// <summary>
/// The profile's sets of the master database (internal: no other module reads them).
/// </summary>
internal static class ProfileData
{
    extension(MasterDbContext db)
    {
        /// <summary>
        /// Gets the colours people chose for the interface.
        /// </summary>
        public DbSet<UserPalette> UserPalettes => db.Set<UserPalette>();
    }
}
