using ODC.Modules.Communication.Chats.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Commands.HideChatMessage;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="MessageId">The message.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record HideChatMessageCommand(Guid ChatId, Guid MessageId) : ICommand<Result<ChatMessageDto>>;
