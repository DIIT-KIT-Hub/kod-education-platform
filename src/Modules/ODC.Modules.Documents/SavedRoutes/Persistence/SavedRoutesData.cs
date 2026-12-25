using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.SavedRoutes.Persistence;

/// <summary>
/// The sets of the saved routes in the organization's database.
/// </summary>
internal static class SavedRoutesData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the saved signing routes.
        /// </summary>
        public DbSet<SavedRoute> SavedRoutes => db.Set<SavedRoute>();

        /// <summary>
        /// Gets the places of the saved routes.
        /// </summary>
        public DbSet<SavedRouteSigner> SavedRouteSigners => db.Set<SavedRouteSigner>();
    }
}
