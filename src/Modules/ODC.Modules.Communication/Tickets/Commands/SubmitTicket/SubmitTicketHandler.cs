using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Commands.SubmitTicket;

/// <summary>
/// Stores the files, saves the request and tells the handlers. Stored files are deleted when anything fails.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared request rules.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SubmitTicketHandler(
    MasterDbContext db,
    ICurrentUser currentUser,
    TicketService desk,
    TimeProvider timeProvider) : IRequestHandler<SubmitTicketCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(SubmitTicketCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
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
                await desk.DeleteUnsavedAsync(stored);
                return attachments.Error;
            }

            var (ticket, description) = Ticket.Submit(me, request.Category, request.Priority, request.Subject, request.Description, attachments.Value, timeProvider.GetUtcNow());
            db.Tickets.Add(ticket);
            db.TicketMessages.Add(description);
            var id = ticket.Id;
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception))
            {
                // The answer to the commit was lost, and the save made again met its own rows: the request is there.
                db.DiscardChanges();
                if (!await db.Tickets.AnyAsync(t => t.Id == id, cancellationToken))
                {
                    throw;
                }
            }

            return id;
        }
        catch (DomainException exception)
        {
            await desk.DeleteUnsavedAsync(stored);
            return Error.Validation(exception.Message);
        }
        catch
        {
            await desk.DeleteUnsavedAsync(stored);
            throw;
        }
    }
}
