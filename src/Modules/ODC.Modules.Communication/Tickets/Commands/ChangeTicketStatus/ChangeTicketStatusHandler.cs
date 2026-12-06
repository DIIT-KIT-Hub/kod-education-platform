using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Commands.ChangeTicketStatus;

/// <summary>
/// Changes the state (the domain checks who may) and tells the other side.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared request rules.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ChangeTicketStatusHandler(MasterDbContext db, ICurrentUser currentUser, TicketService desk, TimeProvider timeProvider)
    : IRequestHandler<ChangeTicketStatusCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ChangeTicketStatusCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return TicketService.NotFound();
        }

        var ticket = await desk.GetVisibleAsync(request.Id, me, cancellationToken);
        if (ticket is null)
        {
            return TicketService.NotFound();
        }

        try
        {
            db.TicketMessages.Add(ticket.ChangeStatus(me, desk.IsHandler, request.Status, timeProvider.GetUtcNow()));
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }

        return Result.Success();
    }
}
