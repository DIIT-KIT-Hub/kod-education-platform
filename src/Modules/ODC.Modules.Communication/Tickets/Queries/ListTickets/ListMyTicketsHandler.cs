using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.Communication.Tickets.Queries.ListTickets;

/// <summary>
/// Reads the current user's requests.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared request rules.</param>
internal sealed class ListMyTicketsHandler(MasterDbContext db, ICurrentUser currentUser, TicketService desk) : IRequestHandler<ListMyTicketsQuery, PagedResult<TicketListItemDto>>
{
    /// <inheritdoc />
    public async Task<PagedResult<TicketListItemDto>> HandleAsync(ListMyTicketsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return PagedResult<TicketListItemDto>.Empty(request);
        }

        return await desk.MapToListItems(TicketService.Filter(db.Tickets.AsNoTracking().Where(t => t.AuthorId == me), request, me)).ToPagedResultAsync(request, cancellationToken);
    }
}
