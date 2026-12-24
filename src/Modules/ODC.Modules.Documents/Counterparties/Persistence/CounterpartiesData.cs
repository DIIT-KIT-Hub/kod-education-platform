using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Counterparties.Persistence;

/// <summary>
/// The sets of the directory of counterparties in the organization's database.
/// </summary>
internal static class CounterpartiesData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the counterparties.
        /// </summary>
        public DbSet<Counterparty> Counterparties => db.Set<Counterparty>();

        /// <summary>
        /// Gets the contacts of the counterparties.
        /// </summary>
        public DbSet<CounterpartyContact> CounterpartyContacts => db.Set<CounterpartyContact>();

        /// <summary>
        /// Gets the counterparties the documents name.
        /// </summary>
        public DbSet<DocumentCounterparty> DocumentCounterparties => db.Set<DocumentCounterparty>();

        /// <summary>
        /// Gets the counterparties the documents named when they were last sent.
        /// </summary>
        public DbSet<SentVersionCounterparty> SentVersionCounterparties => db.Set<SentVersionCounterparty>();
    }
}
