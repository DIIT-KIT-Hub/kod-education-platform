using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets;

/// <summary>
/// Writes a message in an open request. The first answer of a handler takes the request into work; an answer of the
/// author to a waiting or resolved request brings it back.
/// </summary>
public static class CommentOnTicket
{
    /// <summary>
    /// The request.
    /// </summary>
    /// <param name="Id">The ticket.</param>
    /// <param name="Body">The text.</param>
    /// <param name="Files">The attached files.</param>
    [NoPermission("Every person writes requests to the support: the handler lets in the author and the handlers only.")]
    public sealed record Command(Guid Id, string? Body, IReadOnlyList<FileUpload> Files) : ICommand<Result>;

    /// <summary>
    /// Stores the files, adds the message (and the automatic changes) and tells the other side.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="currentUser">The current user.</param>
    /// <param name="desk">The shared request rules.</param>
    /// <param name="timeProvider">The clock.</param>
    internal sealed class Handler(MasterDbContext db, ICurrentUser currentUser, TicketDesk desk, TimeProvider timeProvider)
        : IRequestHandler<Command, Result>
    {
        /// <summary>
        /// How many times a message is tried on a request that another request changed meanwhile.
        /// </summary>
        private const int CommentAttempts = 3;

        /// <inheritdoc />
        public async Task<Result> HandleAsync(Command request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (currentUser.Id is not { } me)
            {
                return TicketDesk.NotFound();
            }

            var ticket = await desk.VisibleAsync(request.Id, me, cancellationToken);
            if (ticket is null)
            {
                return TicketDesk.NotFound();
            }

            if (!ticket.IsOpen)
            {
                return Error.Validation(Texts.T("Звернення закрито: відповісти на нього не можна."));
            }

            var stored = new List<string>();
            try
            {
                var attachments = await desk.StoreAsync(request.Files, stored, cancellationToken);
                if (!attachments.IsSuccess)
                {
                    await desk.DeleteAsync(stored, cancellationToken);
                    return attachments.Error;
                }

                var name = await desk.NameOfAsync(me, cancellationToken);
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
                        ticket = await desk.VisibleAsync(request.Id, me, cancellationToken);
                        if (ticket is not { IsOpen: true })
                        {
                            await desk.DeleteAsync(stored, CancellationToken.None);
                            return ticket is null ? TicketDesk.NotFound() : Error.Validation(Texts.T("Звернення закрито: відповісти на нього не можна."));
                        }
                    }
                }
            }
            catch (DomainException exception)
            {
                await desk.DeleteAsync(stored, cancellationToken);
                return Error.Validation(exception.Message);
            }
            catch
            {
                await desk.DeleteAsync(stored, CancellationToken.None);
                throw;
            }
        }
    }

    /// <summary>
    /// <c>POST /api/v1/tickets/{id}/messages</c> (multipart).
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api)
            => TicketDesk.MapTickets(api).MapPost("{id:guid}/messages", HandleAsync).WithMetadata(new RequestSizeLimitAttribute(FileRules.MaxChatMessageSize + (1024 * 1024)));

        /// <summary>
        /// Writes a message in a request (multipart: the text and up to ten files).
        /// </summary>
        /// <param name="id">The ticket.</param>
        /// <param name="form">The message.</param>
        /// <param name="files">The attached files.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>204 on success.</returns>
        private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
            Guid id,
            [FromForm] TicketMessageForm form,
            IFormFileCollection? files,
            IRequestHandler<Command, Result> handler,
            CancellationToken cancellationToken)
            => (await FormFiles.WithUploadsAsync(files, uploads => handler.HandleAsync(new Command(id, form.Body, uploads), cancellationToken))).ToNoContent();
    }
}
