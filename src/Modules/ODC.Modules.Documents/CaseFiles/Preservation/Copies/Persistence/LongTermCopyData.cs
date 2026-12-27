using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Persistence;

/// <summary>
/// The sets of the long-term copies.
/// </summary>
internal static class LongTermCopyData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the long-term copies.
        /// </summary>
        public DbSet<LongTermCopy> LongTermCopies => db.Set<LongTermCopy>();

        /// <summary>
        /// Gets the time-stamps the cabinet put on them.
        /// </summary>
        public DbSet<LongTermCopyStamp> LongTermCopyStamps => db.Set<LongTermCopyStamp>();
    }
}
