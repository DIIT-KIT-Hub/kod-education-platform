using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Acquaintance.Persistence;

/// <summary>
/// The sets of the acquaintance in the organization's database.
/// </summary>
internal static class AcquaintanceData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the rounds.
        /// </summary>
        public DbSet<AcquaintanceRound> AcquaintanceRounds => db.Set<AcquaintanceRound>();

        /// <summary>
        /// Gets the people of the rounds.
        /// </summary>
        public DbSet<AcquaintanceEntry> AcquaintanceEntries => db.Set<AcquaintanceEntry>();

        /// <summary>
        /// Gets the signatures of the acknowledgements.
        /// </summary>
        public DbSet<AcquaintanceSignature> AcquaintanceSignatures => db.Set<AcquaintanceSignature>();

        /// <summary>
        /// Gets the marks of the reminders.
        /// </summary>
        public DbSet<AcquaintanceNotice> AcquaintanceNotices => db.Set<AcquaintanceNotice>();
    }
}
