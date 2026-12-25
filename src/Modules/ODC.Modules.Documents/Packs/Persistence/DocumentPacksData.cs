using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Packs.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Packs.Persistence;

/// <summary>
/// The set of the installed packs in the organization's database.
/// </summary>
internal static class DocumentPacksData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the installations of the packs.
        /// </summary>
        public DbSet<InstalledDocumentPack> InstalledDocumentPacks => db.Set<InstalledDocumentPack>();
    }
}
