using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Commands.AssignTicket;

/// <summary>
/// Assigns and tells the new handler.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared request rules.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AssignTicketHandler(MasterDbContext db, ICurrentUser currentUser, TicketService desk, TimeProvider timeProvider)
    : IRequestHandler<AssignTicketCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(AssignTicketCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Forbidden();
        }

        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (ticket is null)
        {
            return TicketService.NotFound();
        }

        string? name = null;
        if (request.AssigneeId is { } assignee)
        {
            if (!(await desk.GetHandlerIdsAsync(cancellationToken)).Contains(assignee))
            {
                return Error.Validation(Texts.T("Звернення можна призначити лише тому, хто опрацьовує звернення."));
            }

            name = await desk.GetNameAsync(assignee, cancellationToken);
        }

        var note = ticket.Assign(me, request.AssigneeId, name, timeProvider.GetUtcNow());
        if (note is null)
        {
            return Result.Success();
        }

        db.TicketMessages.Add(note);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
