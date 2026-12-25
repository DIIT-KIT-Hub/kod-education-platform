using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Contracts.Persistence;

/// <summary>
/// The sets of the contracts in the organization's database.
/// </summary>
internal static class ContractsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the cards of the contracts.
        /// </summary>
        public DbSet<ContractTerms> ContractTerms => db.Set<ContractTerms>();

        /// <summary>
        /// Gets the changes of the terms of completed contracts.
        /// </summary>
        public DbSet<ContractTermChange> ContractTermChanges => db.Set<ContractTermChange>();

        /// <summary>
        /// Gets the marks of the reminders.
        /// </summary>
        public DbSet<ContractNotice> ContractNotices => db.Set<ContractNotice>();
    }
}
