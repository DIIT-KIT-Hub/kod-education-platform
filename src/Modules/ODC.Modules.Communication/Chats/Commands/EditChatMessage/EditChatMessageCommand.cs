using ODC.Modules.Communication.Chats.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Commands.EditChatMessage;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="MessageId">The message.</param>
/// <param name="Body">The body.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record EditChatMessageCommand(Guid ChatId, Guid MessageId, string? Body) : ICommand<Result<ChatMessageDto>>;
