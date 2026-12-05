using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Contracts;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Modules.Notifications.Contracts;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Models;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets;

/// <summary>
/// Gets a request with its history (its author or a handler) and marks the notifications about it read.
/// </summary>
public static class GetTicket
{
    /// <summary>
    /// The request.
    /// </summary>
    /// <param name="Id">The ticket.</param>
    [NoPermission("Every person writes requests to the support: the handler lets in the author and the handlers only.")]
    public sealed record Query(Guid Id) : IQuery<Result<TicketDetails>>;

    /// <summary>
    /// Reads the request; handlers also see the author's position and e-mail.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="directory">The positions of people.</param>
    /// <param name="currentUser">The current user.</param>
    /// <param name="desk">The shared request rules.</param>
    /// <param name="domainEvents">Raises what the user has seen (their notifications about it are done).</param>
    internal sealed class Handler(MasterDbContext db, PositionDirectory directory, ICurrentUser currentUser, TicketDesk desk, DomainEvents domainEvents) : IRequestHandler<Query, Result<TicketDetails>>
    {
        /// <inheritdoc />
        public async Task<Result<TicketDetails>> HandleAsync(Query request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            var id = request.Id;
            if (currentUser.Id is not { } me)
            {
                return TicketDesk.NotFound();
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
                    Author = new UserRef(t.AuthorId, t.Author!.LastName + " " + t.Author.FirstName + (t.Author.MiddleName != null ? " " + t.Author.MiddleName : string.Empty), t.Author.PhotoId),
                    t.Author.Email,
                    Assignee = t.AssigneeId == null
                        ? null
                        : new UserRef(t.Assignee!.Id, t.Assignee.LastName + " " + t.Assignee.FirstName + (t.Assignee.MiddleName != null ? " " + t.Assignee.MiddleName : string.Empty), t.Assignee.PhotoId),
                    t.CreatedAt,
                    t.LastActivityAt,
                })
                .FirstOrDefaultAsync(cancellationToken);
            if (row is null)
            {
                return TicketDesk.NotFound();
            }

            var messages = await desk.LoadMessagesAsync(row.Id, row.AuthorId, cancellationToken);
            domainEvents.Raise(new ItemSeen(me, id));

            var isMine = row.AuthorId == me;
            var open = row.Status != TicketStatus.Closed;
            return new TicketDetails(
                row.Id,
                row.Number,
                row.Subject,
                row.Category,
                row.Priority,
                row.Status,
                row.Author,
                handler ? (await directory.PrimaryAsync(row.AuthorId, cancellationToken))?.InUnit : null,
                handler ? row.Email : null,
                row.Assignee,
                row.CreatedAt,
                row.LastActivityAt,
                messages,
                isMine,
                handler,
                open,
                open && (handler || isMine));
        }
    }

    /// <summary>
    /// <c>GET /api/v1/tickets/{id}</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => TicketDesk.MapTickets(api).MapGet("{id:guid}", HandleAsync);

        /// <summary>
        /// Gets a request with its history.
        /// </summary>
        /// <param name="id">The ticket.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The request with its history.</returns>
        private static async Task<Results<Ok<TicketDetails>, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<Query, Result<TicketDetails>> handler, CancellationToken cancellationToken)
            => (await handler.HandleAsync(new Query(id), cancellationToken)).ToOk();
    }
}
