using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Commands.CommentOnTicket;

/// <summary>
/// Stores the files, adds the message (and the automatic changes) and tells the other side.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared request rules.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class CommentOnTicketHandler(MasterDbContext db, ICurrentUser currentUser, TicketService desk, TimeProvider timeProvider)
    : IRequestHandler<CommentOnTicketCommand, Result>
{
    /// <summary>
    /// How many times a message is tried on a request that another request changed meanwhile.
    /// </summary>
    private const int CommentAttempts = 3;

    /// <inheritdoc />
    public async Task<Result> HandleAsync(CommentOnTicketCommand request, CancellationToken cancellationToken)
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

        if (!ticket.IsOpen)
        {
            return Error.Validation(Texts.T("Звернення закрито: відповісти на нього не можна."));
        }

        var reserved = await desk.ReserveAsync(me, request.Files, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        var stored = new List<string>();
        try
        {
            var attachments = await desk.SaveAttachmentsAsync(request.Files, stored, cancellationToken);
            if (!attachments.IsSuccess)
            {
                await desk.DeleteAttachmentsAsync(stored, cancellationToken);
                return attachments.Error;
            }

            var name = await desk.GetNameAsync(me, cancellationToken);
            for (var attempt = 1; ; attempt++)
            {
                db.TicketMessages.AddRange(ticket.Comment(me, name, desk.IsHandler, request.Body, attachments.Value, timeProvider.GetUtcNow()));
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                    return Result.Success();
                }
                catch (DbUpdateConcurrencyException) when (attempt < CommentAttempts)
                {
                    // The other side answered or a handler changed the request meanwhile (its row version): the
                    // message goes on top of the newest state, with the automatic changes worked out again.
                    db.DiscardChanges();
                    ticket = await desk.GetVisibleAsync(request.Id, me, cancellationToken);
                    if (ticket is not { IsOpen: true })
                    {
                        await desk.DeleteAttachmentsAsync(stored, CancellationToken.None);
                        return ticket is null ? TicketService.NotFound() : Error.Validation(Texts.T("Звернення закрито: відповісти на нього не можна."));
                    }
                }
            }
        }
        catch (DomainException exception)
        {
            await desk.DeleteAttachmentsAsync(stored, cancellationToken);
            return Error.Validation(exception.Message);
        }
        catch
        {
            await desk.DeleteAttachmentsAsync(stored, CancellationToken.None);
            throw;
        }
    }
}
