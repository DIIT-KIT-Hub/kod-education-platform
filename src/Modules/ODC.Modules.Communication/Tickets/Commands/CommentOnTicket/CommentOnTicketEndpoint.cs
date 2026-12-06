using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel;

namespace ODC.Modules.Communication.Tickets.Commands.CommentOnTicket;

/// <summary>
/// <c>POST /api/v1/tickets/{id}/messages</c> (multipart).
/// </summary>
internal sealed class CommentOnTicketEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => TicketService.MapTickets(api).MapPost("{id:guid}/messages", HandleAsync).WithMetadata(new RequestSizeLimitAttribute(FileRules.MaxChatMessageSize + (1024 * 1024)));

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
        [FromForm] TicketMessageFormDto form,
        IFormFileCollection? files,
        IRequestHandler<CommentOnTicketCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await FormFiles.RunWithUploadsAsync(files, uploads => handler.HandleAsync(new CommentOnTicketCommand(id, form.Body, uploads), cancellationToken))).ToNoContent();
}
