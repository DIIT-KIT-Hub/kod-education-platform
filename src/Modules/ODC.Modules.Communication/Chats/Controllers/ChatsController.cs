using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Modules.Communication.Chats.Commands.AddChatMembers;
using ODC.Modules.Communication.Chats.Commands.ClearChatHistory;
using ODC.Modules.Communication.Chats.Commands.CreateGroupChat;
using ODC.Modules.Communication.Chats.Commands.DeleteChat;
using ODC.Modules.Communication.Chats.Commands.DeleteChatMessage;
using ODC.Modules.Communication.Chats.Commands.EditChatMessage;
using ODC.Modules.Communication.Chats.Commands.ForwardChatMessages;
using ODC.Modules.Communication.Chats.Commands.HideChatMessage;
using ODC.Modules.Communication.Chats.Commands.MarkChatRead;
using ODC.Modules.Communication.Chats.Commands.OpenDirectChat;
using ODC.Modules.Communication.Chats.Commands.PostChatMessage;
using ODC.Modules.Communication.Chats.Commands.ReactToChatMessage;
using ODC.Modules.Communication.Chats.Commands.RemoveChatMember;
using ODC.Modules.Communication.Chats.Commands.RenameChat;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Queries.DownloadChatAttachment;
using ODC.Modules.Communication.Chats.Queries.GetChat;
using ODC.Modules.Communication.Chats.Queries.GetChatMessages;
using ODC.Modules.Communication.Chats.Queries.ListChats;
using ODC.Modules.Communication.Chats.Queries.SearchChatPeople;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Reactions;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Controllers;

/// <summary>
/// One-to-one and group chats, their people and their messages.
/// </summary>
[Route("api/v1/chats")]
[RequirePermission(Permissions.Chats.Use)]
internal sealed class ChatsController : ApiControllerBase
{
    /// <summary>
    /// Lists the chats of the current user.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The chats.</returns>
    [HttpGet]
    public async Task<Ok<IReadOnlyList<ChatSummaryDto>>> ListChatsAsync(
        IRequestHandler<ListChatsQuery, IReadOnlyList<ChatSummaryDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListChatsQuery(), cancellationToken));

    /// <summary>
    /// Finds people to write to.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">The search text.</param>
    /// <returns>The people.</returns>
    [HttpGet("people")]
    [EnableRateLimiting(RateLimitPolicies.PeopleSearch)]
    public async Task<Ok<IReadOnlyList<UserLookupItemDto>>> SearchChatPeopleAsync(
        IRequestHandler<SearchChatPeopleQuery, IReadOnlyList<UserLookupItemDto>> handler,
        CancellationToken cancellationToken,
        string? term = null)
        => TypedResults.Ok(await handler.HandleAsync(new SearchChatPeopleQuery(term), cancellationToken));

    /// <summary>
    /// Opens the one-to-one chat with a person.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The chat.</returns>
    [HttpPost("direct")]
    public async Task<Results<Ok<ChatIdResponseDto>, ProblemHttpResult>> OpenDirectChatAsync(
        OpenDirectChatRequestDto person,
        IRequestHandler<OpenDirectChatCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new OpenDirectChatCommand(person.UserId), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(new ChatIdResponseDto(result.Value)) : result.Error.ToProblem();
    }

    /// <summary>
    /// Creates a group chat.
    /// </summary>
    /// <param name="group">The title and the members.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the chat.</returns>
    [HttpPost]
    public async Task<Results<Created<ChatIdResponseDto>, ProblemHttpResult>> CreateGroupChatAsync(
        CreateGroupChatRequestDto group,
        IRequestHandler<CreateGroupChatCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new CreateGroupChatCommand(group.Title, group.MemberIds), cancellationToken);
        return result.IsSuccess ? TypedResults.Created($"{ApiRoutes.Root}/chats/{result.Value}", new ChatIdResponseDto(result.Value)) : result.Error.ToProblem();
    }

    /// <summary>
    /// Gets a chat with its members.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The chat or the problem.</returns>
    [HttpGet("{id:guid}")]
    public async Task<Results<Ok<ChatDetailsDto>, ProblemHttpResult>> GetChatAsync(
        Guid id,
        IRequestHandler<GetChatQuery, Result<ChatDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetChatQuery(id), cancellationToken)).ToOk();

    /// <summary>
    /// Renames a group chat.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="title">The new title.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}/title")]
    public async Task<Results<NoContent, ProblemHttpResult>> RenameChatAsync(
        Guid id,
        ChatTitleRequestDto title,
        IRequestHandler<RenameChatCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RenameChatCommand(id, title.Title), cancellationToken)).ToNoContent();

    /// <summary>
    /// Deletes a chat for everyone.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("{id:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteChatAsync(
        Guid id,
        IRequestHandler<DeleteChatCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteChatCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Clears the history for the current user.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPost("{id:guid}/clear")]
    public async Task<Results<NoContent, ProblemHttpResult>> ClearChatHistoryAsync(
        Guid id,
        IRequestHandler<ClearChatHistoryCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ClearChatHistoryCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Moves the read position of the current user.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="read">The last read number.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}/read")]
    public async Task<Results<NoContent, ProblemHttpResult>> MarkChatReadAsync(
        Guid id,
        ChatReadRequestDto read,
        IRequestHandler<MarkChatReadCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new MarkChatReadCommand(id, read.Sequence), cancellationToken)).ToNoContent();

    /// <summary>
    /// Adds people to a group chat.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="members">The people.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPost("{id:guid}/members")]
    public async Task<Results<NoContent, ProblemHttpResult>> AddChatMembersAsync(
        Guid id,
        ChatMembersRequestDto members,
        IRequestHandler<AddChatMembersCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AddChatMembersCommand(id, members.UserIds), cancellationToken)).ToNoContent();

    /// <summary>
    /// Removes a member or leaves a group chat.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="userId">The member.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("{id:guid}/members/{userId:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> RemoveChatMemberAsync(
        Guid id,
        Guid userId,
        IRequestHandler<RemoveChatMemberCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemoveChatMemberCommand(id, userId), cancellationToken)).ToNoContent();

    /// <summary>
    /// Gets one page of messages.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="before">The newest number to stop before (older messages).</param>
    /// <param name="after">The number to continue after (newer messages).</param>
    /// <param name="limit">The page size.</param>
    /// <returns>The page or the problem.</returns>
    [HttpGet("{id:guid}/messages")]
    public async Task<Results<Ok<ChatMessagePageDto>, ProblemHttpResult>> GetChatMessagesAsync(
        Guid id,
        IRequestHandler<GetChatMessagesQuery, Result<ChatMessagePageDto>> handler,
        CancellationToken cancellationToken,
        long? before = null,
        long? after = null,
        int limit = ChatService.PageSize)
        => (await handler.HandleAsync(new GetChatMessagesQuery(id, before, after, limit), cancellationToken)).ToOk();

    /// <summary>
    /// Sends a message (multipart: the client id, the text and up to ten files).
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="form">The client id and the text.</param>
    /// <param name="files">The attached files.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The message as the members see it.</returns>
    [HttpPost("{id:guid}/messages")]
    [EnableRateLimiting(RateLimitPolicies.ChatMessages)]
    [RequestSizeLimit(UploadRequestLimits.Message)]
    public async Task<Results<Ok<ChatMessageDto>, ProblemHttpResult>> PostChatMessageAsync(
        Guid id,
        [FromForm] SendChatMessageFormDto form,
        IFormFileCollection? files,
        IRequestHandler<PostChatMessageCommand, Result<ChatMessageDto>> handler,
        CancellationToken cancellationToken)
        => (await FormFiles.RunWithUploadsAsync(files, uploads => handler.HandleAsync(new PostChatMessageCommand(id, new SendChatMessage(form.ClientId, form.Body, uploads)), cancellationToken))).ToOk();

    /// <summary>
    /// Edits an own message.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="message">The new text.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The changed message.</returns>
    [HttpPut("{id:guid}/messages/{messageId:guid}")]
    public async Task<Results<Ok<ChatMessageDto>, ProblemHttpResult>> EditChatMessageAsync(
        Guid id,
        Guid messageId,
        ChatMessageRequestDto message,
        IRequestHandler<EditChatMessageCommand, Result<ChatMessageDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EditChatMessageCommand(id, messageId, message.Body), cancellationToken)).ToOk();

    /// <summary>
    /// Deletes an own message for everyone.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("{id:guid}/messages/{messageId:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteChatMessageAsync(
        Guid id,
        Guid messageId,
        IRequestHandler<DeleteChatMessageCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteChatMessageCommand(id, messageId), cancellationToken)).ToNoContent();

    /// <summary>
    /// Hides a message for the current user.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The placeholder.</returns>
    [HttpPost("{id:guid}/messages/{messageId:guid}/hide")]
    public async Task<Results<Ok<ChatMessageDto>, ProblemHttpResult>> HideChatMessageAsync(
        Guid id,
        Guid messageId,
        IRequestHandler<HideChatMessageCommand, Result<ChatMessageDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new HideChatMessageCommand(id, messageId), cancellationToken)).ToOk();

    /// <summary>
    /// Forwards messages of another chat into this one.
    /// </summary>
    /// <param name="id">The target chat.</param>
    /// <param name="forward">The source chat and the messages.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new messages.</returns>
    [HttpPost("{id:guid}/forward")]
    [EnableRateLimiting(RateLimitPolicies.ChatMessages)]
    public async Task<Results<Ok<IReadOnlyList<ChatMessageDto>>, ProblemHttpResult>> ForwardChatMessagesAsync(
        Guid id,
        ForwardChatMessagesRequestDto forward,
        IRequestHandler<ForwardChatMessagesCommand, Result<IReadOnlyList<ChatMessageDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ForwardChatMessagesCommand(id, forward.SourceChatId, forward.MessageIds), cancellationToken)).ToOk();

    /// <summary>
    /// Sets the current user's reaction to a message.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="kind">The reaction.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The changed message.</returns>
    [HttpPost("{id:guid}/messages/{messageId:guid}/reactions/{kind}")]
    public async Task<Results<Ok<ChatMessageDto>, ProblemHttpResult>> ReactToChatMessageAsync(
        Guid id,
        Guid messageId,
        ReactionKind kind,
        IRequestHandler<ReactToChatMessageCommand, Result<ChatMessageDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReactToChatMessageCommand(id, messageId, kind), cancellationToken)).ToOk();

    /// <summary>
    /// Downloads a file of a message, or a photo in full size.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="attachmentId">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file stream.</returns>
    [HttpGet("{id:guid}/attachments/{attachmentId:guid}")]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK, MediaTypeNames.Application.Octet)]
    [LongAnswer]
    public Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadChatAttachmentAsync(
        Guid id,
        Guid attachmentId,
        IRequestHandler<DownloadChatAttachmentQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => OpenAsync(new DownloadChatAttachmentQuery(id, attachmentId, false), handler, cancellationToken);

    /// <summary>
    /// Gets the thumbnail of a photo.
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="attachmentId">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The thumbnail stream.</returns>
    [HttpGet("{id:guid}/attachments/{attachmentId:guid}/thumb")]
    [ProducesResponseType(typeof(void), StatusCodes.Status200OK, MediaTypeNames.Image.Avif)]
    [LongAnswer]
    public Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadChatAttachmentThumbnailAsync(
        Guid id,
        Guid attachmentId,
        IRequestHandler<DownloadChatAttachmentQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => OpenAsync(new DownloadChatAttachmentQuery(id, attachmentId, true), handler, cancellationToken);

    /// <summary>
    /// Opens the file. The browser keeps a photo but asks for it every time by its entity tag (an attachment never changes
    /// under its identifier), so whoever left the chat no longer sees it (audit OBJ-08).
    /// </summary>
    /// <param name="query">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file or the problem.</returns>
    private async Task<Results<FileStreamHttpResult, ProblemHttpResult>> OpenAsync(
        DownloadChatAttachmentQuery query,
        IRequestHandler<DownloadChatAttachmentQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(query, cancellationToken);
        return result.ToRevalidatedPhoto(Response, query.AttachmentId, query.Thumbnail);
    }
}
