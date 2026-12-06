using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Queries.ListTickets;

/// <summary>
/// Reads all requests.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared request rules.</param>
internal sealed class ListAllTicketsHandler(MasterDbContext db, ICurrentUser currentUser, TicketService desk) : IRequestHandler<ListAllTicketsQuery, Result<PagedResult<TicketListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<TicketListItemDto>>> HandleAsync(ListAllTicketsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Forbidden();
        }

        return await desk.MapToListItems(TicketService.Filter(db.Tickets.AsNoTracking(), request, me)).ToPagedResultAsync(request, cancellationToken);
    }
}
