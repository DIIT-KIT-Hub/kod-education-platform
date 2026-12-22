using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Queries.GetTicket;

/// <summary>
/// Reads the request; handlers also see the author's position and e-mail.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="directory">The positions of people.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared request rules.</param>
/// <param name="domainEvents">Raises what the user has seen (their notifications about it are done).</param>
internal sealed class GetTicketHandler(MasterDbContext db, PositionDirectory directory, ICurrentUser currentUser, TicketService desk, DomainEvents domainEvents) : IRequestHandler<GetTicketQuery, Result<TicketDetailsDto>>
{
    /// <inheritdoc />
    public async Task<Result<TicketDetailsDto>> HandleAsync(GetTicketQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        if (currentUser.Id is not { } me)
        {
            return TicketService.NotFound();
        }

        var handler = desk.IsHandler;
        var row = await db.Tickets
            .AsNoTracking()
            .Where(t => t.Id == id && (handler || t.AuthorId == me))
            .Select(static t => new
            {
                t.Id,
                t.Number,
                t.Subject,
                t.Category,
                t.Priority,
                t.Status,
                t.AuthorId,
                Author = new UserRefDto(t.AuthorId, t.Author!.LastName + " " + t.Author.FirstName + (t.Author.MiddleName != null ? " " + t.Author.MiddleName : string.Empty), t.Author.PhotoId),
                t.Author.Email,
                Assignee = t.AssigneeId == null
                    ? null
                    : new UserRefDto(t.Assignee!.Id, t.Assignee.LastName + " " + t.Assignee.FirstName + (t.Assignee.MiddleName != null ? " " + t.Assignee.MiddleName : string.Empty), t.Assignee.PhotoId),
                t.CreatedAt,
                t.LastActivityAt,
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return TicketService.NotFound();
        }

        var history = await desk.GetHistoryAsync(row.Id, row.AuthorId, before: null, cancellationToken);
        domainEvents.Raise(new ItemSeen(me, id));

        var isMine = row.AuthorId == me;
        var open = row.Status != TicketStatus.Closed;
        return new TicketDetailsDto(
            row.Id,
            row.Number,
            row.Subject,
            row.Category,
            row.Priority,
            row.Status,
            row.Author,
            handler ? (await directory.GetPrimaryAsync(row.AuthorId, cancellationToken))?.InUnit : null,
            handler ? row.Email : null,
            row.Assignee,
            row.CreatedAt,
            row.LastActivityAt,
            history.HasEarlier ? await desk.GetDescriptionAsync(row.Id, row.AuthorId, cancellationToken) : null,
            history.Messages,
            history.HasEarlier,
            isMine,
            handler,
            open,
            open && (handler || isMine));
    }
}
