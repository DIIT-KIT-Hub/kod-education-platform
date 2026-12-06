using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel;

namespace ODC.Modules.Communication.Tickets.Commands.SubmitTicket;

/// <summary>
/// <c>POST /api/v1/tickets</c> (multipart).
/// </summary>
internal sealed class SubmitTicketEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
        => TicketService.MapTickets(api).MapPost(string.Empty, HandleAsync).WithMetadata(new RequestSizeLimitAttribute(FileRules.MaxChatMessageSize + (1024 * 1024)));

    /// <summary>
    /// Submits a request (multipart: the fields and up to ten files).
    /// </summary>
    /// <param name="form">The request.</param>
    /// <param name="files">The attached files.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the request.</returns>
    private static async Task<Results<Created<TicketIdResponseDto>, ProblemHttpResult>> HandleAsync(
        [FromForm] SubmitTicketFormDto form,
        IFormFileCollection? files,
        IRequestHandler<SubmitTicketCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var result = await FormFiles.RunWithUploadsAsync(files, uploads => handler.HandleAsync(
            new SubmitTicketCommand(form.Category, form.Priority, form.Subject, form.Description, uploads),
            cancellationToken));
        return result.IsSuccess
            ? TypedResults.Created($"{ApiEndpoints.Base}/tickets/{result.Value}", new TicketIdResponseDto(result.Value))
            : result.Error.ToProblem();
    }
}
