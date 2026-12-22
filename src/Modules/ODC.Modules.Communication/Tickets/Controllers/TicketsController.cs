using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Modules.Communication.Tickets.Commands.AssignTicket;
using ODC.Modules.Communication.Tickets.Commands.ChangeTicketStatus;
using ODC.Modules.Communication.Tickets.Commands.ClassifyTicket;
using ODC.Modules.Communication.Tickets.Commands.CommentOnTicket;
using ODC.Modules.Communication.Tickets.Commands.SubmitTicket;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Queries.DownloadTicketAttachment;
using ODC.Modules.Communication.Tickets.Queries.GetTicket;
using ODC.Modules.Communication.Tickets.Queries.GetTicketHistory;
using ODC.Modules.Communication.Tickets.Queries.ListTickets;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Tickets.Controllers;

/// <summary>
/// Requests to the support: everyone writes and reads their own, the people who handle them see all.
/// </summary>
[Route("api/v1/tickets")]
internal sealed class TicketsController : ApiControllerBase
{
    /// <summary>
    /// Lists the requests of the current user.
    /// </summary>
    /// <param name="query">The search, filters, sorting and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    [HttpGet("mine")]
    public async Task<Ok<PagedResult<TicketListItemDto>>> ListMyTicketsAsync(
        [FromQuery] ListMyTicketsQuery query,
        IRequestHandler<ListMyTicketsQuery, PagedResult<TicketListItemDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));

    /// <summary>
    /// Lists the requests of all users.
    /// </summary>
    /// <param name="query">The search, filters, sorting and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [RequirePermission(Permissions.Tickets.Manage)]
    public async Task<Results<Ok<PagedResult<TicketListItemDto>>, ProblemHttpResult>> ListAllTicketsAsync(
        [FromQuery] ListAllTicketsQuery query,
        IRequestHandler<ListAllTicketsQuery, Result<PagedResult<TicketListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();

    /// <summary>
    /// Lists the people who handle requests.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    [HttpGet("handlers")]
    [RequirePermission(Permissions.Tickets.Manage)]
    public async Task<Results<Ok<IReadOnlyList<UserRefDto>>, ProblemHttpResult>> ListTicketHandlersAsync(
        IRequestHandler<ListTicketHandlersQuery, Result<IReadOnlyList<UserRefDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListTicketHandlersQuery(), cancellationToken)).ToOk();

    /// <summary>
    /// Submits a request (multipart: the fields and up to ten files).
    /// </summary>
    /// <param name="form">The request.</param>
    /// <param name="files">The attached files.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the request.</returns>
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Tickets)]
    [RequestSizeLimit(UploadRequestLimits.Message)]
    public async Task<Results<Created<TicketIdResponseDto>, ProblemHttpResult>> SubmitTicketAsync(
        [FromForm] SubmitTicketFormDto form,
        IFormFileCollection? files,
        IRequestHandler<SubmitTicketCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var result = await FormFiles.RunWithUploadsAsync(files, uploads => handler.HandleAsync(
            new SubmitTicketCommand(form.Category!.Value, form.Priority!.Value, form.Subject, form.Description, uploads),
            cancellationToken));
        return result.IsSuccess
            ? TypedResults.Created($"{ApiRoutes.Root}/tickets/{result.Value}", new TicketIdResponseDto(result.Value))
            : result.Error.ToProblem();
    }

    /// <summary>
    /// Gets a request with its history.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The request with its history.</returns>
    [HttpGet("{id:guid}")]
    public async Task<Results<Ok<TicketDetailsDto>, ProblemHttpResult>> GetTicketAsync(
        Guid id,
        IRequestHandler<GetTicketQuery, Result<TicketDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetTicketQuery(id), cancellationToken)).ToOk();

    /// <summary>
    /// Gets the entries of the history before the ones the client has: a request answers with the newest hundred.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="before">The oldest entry the client has.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries.</returns>
    [HttpGet("{id:guid}/messages")]
    public async Task<Results<Ok<TicketHistoryDto>, ProblemHttpResult>> GetTicketHistoryAsync(
        Guid id,
        [FromQuery] Guid before,
        IRequestHandler<GetTicketHistoryQuery, Result<TicketHistoryDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetTicketHistoryQuery(id, before), cancellationToken)).ToOk();

    /// <summary>
    /// Writes a message in a request (multipart: the text and up to ten files).
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="form">The message.</param>
    /// <param name="files">The attached files.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPost("{id:guid}/messages")]
    [EnableRateLimiting(RateLimitPolicies.TicketMessages)]
    [RequestSizeLimit(UploadRequestLimits.Message)]
    public async Task<Results<NoContent, ProblemHttpResult>> CommentOnTicketAsync(
        Guid id,
        [FromForm] TicketMessageFormDto form,
        IFormFileCollection? files,
        IRequestHandler<CommentOnTicketCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await FormFiles.RunWithUploadsAsync(files, uploads => handler.HandleAsync(new CommentOnTicketCommand(id, form.Body, uploads), cancellationToken))).ToNoContent();

    /// <summary>
    /// Assigns a request to a handler or releases it.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="assignee">The handler.</param>
    /// <param name="handler">The handler of the command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}/assignee")]
    [RequirePermission(Permissions.Tickets.Manage)]
    public async Task<Results<NoContent, ProblemHttpResult>> AssignTicketAsync(
        Guid id,
        TicketAssigneeRequestDto assignee,
        IRequestHandler<AssignTicketCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AssignTicketCommand(id, assignee.AssigneeId), cancellationToken)).ToNoContent();

    /// <summary>
    /// Changes the state of a request (a handler; the author may close their own).
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="status">The new state.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}/status")]
    public async Task<Results<NoContent, ProblemHttpResult>> ChangeTicketStatusAsync(
        Guid id,
        TicketStatusRequestDto status,
        IRequestHandler<ChangeTicketStatusCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ChangeTicketStatusCommand(id, status.Status!.Value), cancellationToken)).ToNoContent();

    /// <summary>
    /// Changes the category and the priority of a request.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="classification">The category and priority.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}/classification")]
    [RequirePermission(Permissions.Tickets.Manage)]
    public async Task<Results<NoContent, ProblemHttpResult>> ClassifyTicketAsync(
        Guid id,
        TicketClassificationRequestDto classification,
        IRequestHandler<ClassifyTicketCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ClassifyTicketCommand(id, classification.Category!.Value, classification.Priority!.Value), cancellationToken)).ToNoContent();

    /// <summary>
    /// Downloads a file of a request, or a photo in full size.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="attachmentId">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file stream.</returns>
    [HttpGet("{id:guid}/attachments/{attachmentId:guid}")]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK, MediaTypeNames.Application.Octet)]
    [LongAnswer]
    public Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadTicketAttachmentAsync(
        Guid id,
        Guid attachmentId,
        IRequestHandler<DownloadTicketAttachmentQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => OpenAsync(new DownloadTicketAttachmentQuery(id, attachmentId, Thumbnail: false), handler, cancellationToken);

    /// <summary>
    /// Gets the thumbnail of a photo.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="attachmentId">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The thumbnail.</returns>
    [HttpGet("{id:guid}/attachments/{attachmentId:guid}/thumb")]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK, MediaTypeNames.Image.Avif)]
    [LongAnswer]
    public Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadTicketAttachmentThumbnailAsync(
        Guid id,
        Guid attachmentId,
        IRequestHandler<DownloadTicketAttachmentQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => OpenAsync(new DownloadTicketAttachmentQuery(id, attachmentId, Thumbnail: true), handler, cancellationToken);

    /// <summary>
    /// Opens the file. The browser keeps a photo but asks for it every time by its entity tag (an attachment never changes
    /// under its identifier), so whoever lost access to the request no longer sees it (audit OBJ-08).
    /// </summary>
    /// <param name="query">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file or the problem.</returns>
    private async Task<Results<FileStreamHttpResult, ProblemHttpResult>> OpenAsync(
        DownloadTicketAttachmentQuery query,
        IRequestHandler<DownloadTicketAttachmentQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(query, cancellationToken);
        return result.ToRevalidatedPhoto(Response, query.AttachmentId, query.Thumbnail);
    }
}
