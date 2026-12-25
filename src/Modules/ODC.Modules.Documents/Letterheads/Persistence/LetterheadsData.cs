using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Letterheads.Persistence;

/// <summary>
/// The set of the letterheads in the organization's database.
/// </summary>
internal static class LetterheadsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the letterheads.
        /// </summary>
        public DbSet<Letterhead> Letterheads => db.Set<Letterhead>();
    }
}
