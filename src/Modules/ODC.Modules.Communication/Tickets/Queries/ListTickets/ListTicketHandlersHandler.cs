using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Queries.ListTickets;

/// <summary>
/// Reads the handlers (a system administrator always holds every permission).
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="desk">The shared request rules (who handles requests).</param>
internal sealed class ListTicketHandlersHandler(MasterDbContext db, TicketService desk) : IRequestHandler<ListTicketHandlersQuery, Result<IReadOnlyList<UserRefDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<UserRefDto>>> HandleAsync(ListTicketHandlersQuery request, CancellationToken cancellationToken)
    {
        var ids = await desk.GetHandlerIdsAsync(cancellationToken);
        var handlers = await db.Users
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .OrderBy(static u => u.LastName).ThenBy(static u => u.FirstName)
            .Select(static u => new UserRefDto(u.Id, u.LastName + " " + u.FirstName + (u.MiddleName != null ? " " + u.MiddleName : string.Empty), u.PhotoId))
            .ToListAsync(cancellationToken);
        return handlers;
    }
}
