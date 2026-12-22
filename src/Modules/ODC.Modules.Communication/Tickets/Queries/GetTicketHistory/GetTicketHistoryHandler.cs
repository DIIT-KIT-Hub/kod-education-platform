using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Queries.GetTicketHistory;

/// <summary>
/// Reads the earlier entries of a long history: the request itself answers only the newest ones.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared request rules.</param>
internal sealed class GetTicketHistoryHandler(MasterDbContext db, ICurrentUser currentUser, TicketService desk) : IRequestHandler<GetTicketHistoryQuery, Result<TicketHistoryDto>>
{
    /// <inheritdoc />
    public async Task<Result<TicketHistoryDto>> HandleAsync(GetTicketHistoryQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (id, me, handler) = (request.Id, currentUser.Id, desk.IsHandler);
        var author = await db.Tickets
            .Where(t => t.Id == id && (handler || t.AuthorId == me))
            .Select(static t => (Guid?)t.AuthorId)
            .FirstOrDefaultAsync(cancellationToken);
        return author is { } authorId
            ? await desk.GetHistoryAsync(id, authorId, request.Before, cancellationToken)
            : TicketService.NotFound();
    }
}
