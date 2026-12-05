using Microsoft.EntityFrameworkCore;
using ODC.Web.Infrastructure.Persistence;
using ODC.Web.Modules.Communication.Contracts;
using ODC.Web.Modules.Communication.Tickets.Persistence;

namespace ODC.Web.Modules.Communication.Tickets;

/// <summary>
/// The Communication module's answers to other modules about the requests to the platform support.
/// </summary>
/// <param name="master">The master database (requests live there).</param>
internal sealed class TicketFactsReader(MasterDbContext master) : ITicketFacts
{
    /// <inheritdoc />
    public async Task<TicketFacts?> TicketAsync(Guid ticketId, Guid actorId, CancellationToken cancellationToken)
    {
        var ticket = await master.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);
        return ticket is null ? null : new TicketFacts(ticket.Id, ticket.Number, ticket.Subject, ticket.CounterpartsOf(actorId));
    }
}
