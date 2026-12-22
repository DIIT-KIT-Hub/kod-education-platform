using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Communication.PublicApi;

/// <summary>
/// The Communication module's answers to other modules about the requests to the platform support.
/// </summary>
/// <param name="master">The master database (requests live there).</param>
internal sealed class TicketFactsReader(MasterDbContext master) : ITicketFacts
{
    /// <inheritdoc />
    public async Task<TicketFactsDto?> GetTicketAsync(Guid ticketId, Guid actorId, CancellationToken cancellationToken)
    {
        var ticket = await master.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);
        return ticket is null ? null : new TicketFactsDto(ticket.Id, ticket.Number, ticket.Subject, ticket.AuthorId, ticket.CounterpartsOf(actorId));
    }
}
