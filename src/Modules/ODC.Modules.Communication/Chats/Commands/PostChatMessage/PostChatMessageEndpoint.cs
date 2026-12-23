using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Communication.Attachments.Services;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.PostChatMessage;

/// <summary>
/// <c>POST /api/v1/chats/{id}/messages</c>.
/// </summary>
internal sealed class PostChatMessageEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/messages", HandleAsync)
            .RequireRateLimiting(ChatRateLimitPolicies.ChatMessages)
            .LimitRequestSize(AttachmentRules.MaxRequestSize);

    /// <summary>
    /// Sends a message (multipart: the client id, the text and up to ten files).
    /// </summary>
    /// <param name="id">The chat.</param>
    /// <param name="form">The client id and the text.</param>
    /// <param name="files">The attached files.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The message as the members see it.</returns>
    private static async Task<Results<Ok<ChatMessageDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        [FromForm] SendChatMessageFormDto form,
        IFormFileCollection? files,
        IRequestHandler<PostChatMessageCommand, Result<ChatMessageDto>> handler,
        CancellationToken cancellationToken)
        => (await FormFiles.RunWithUploadsAsync(files, uploads => handler.HandleAsync(new PostChatMessageCommand(id, new SendChatMessage(form.ClientId, form.Body, uploads)), cancellationToken))).ToOk();
}
