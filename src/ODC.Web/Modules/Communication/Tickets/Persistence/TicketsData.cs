using Microsoft.EntityFrameworkCore;
using ODC.Web.Infrastructure.Persistence;
using ODC.Web.Modules.Communication.Tickets.Domain;

namespace ODC.Web.Modules.Communication.Tickets.Persistence;

/// <summary>
/// The Communication module's sets of the database contexts (internal: no other module reads them).
/// </summary>
internal static class TicketsData
{
    extension(MasterDbContext db)
    {
        /// <summary>
        /// Gets the requests to the platform support.
        /// </summary>
        public DbSet<Ticket> Tickets => db.Set<Ticket>();

        /// <summary>
        /// Gets the messages of the requests.
        /// </summary>
        public DbSet<TicketMessage> TicketMessages => db.Set<TicketMessage>();

        /// <summary>
        /// Gets the files of the requests.
        /// </summary>
        public DbSet<TicketAttachment> TicketAttachments => db.Set<TicketAttachment>();
    }
}
