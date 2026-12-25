using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Registration.Persistence;

/// <summary>
/// The sets of the registration journals in the organization's database.
/// </summary>
internal static class RegistrationData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the registration journals.
        /// </summary>
        public DbSet<RegistrationJournal> RegistrationJournals => db.Set<RegistrationJournal>();

        /// <summary>
        /// Gets the units the journals are limited to.
        /// </summary>
        public DbSet<RegistrationJournalUnit> RegistrationJournalUnits => db.Set<RegistrationJournalUnit>();

        /// <summary>
        /// Gets the lines of the journals.
        /// </summary>
        public DbSet<DocumentRegistration> DocumentRegistrations => db.Set<DocumentRegistration>();
    }
}
