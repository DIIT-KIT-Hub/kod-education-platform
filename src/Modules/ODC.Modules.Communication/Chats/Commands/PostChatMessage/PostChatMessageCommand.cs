using ODC.Modules.Communication.Chats.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Commands.PostChatMessage;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="Message">The message.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record PostChatMessageCommand(Guid ChatId, SendChatMessage Message) : ICommand<Result<ChatMessageDto>>;
