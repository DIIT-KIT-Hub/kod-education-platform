using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Reactions.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Commands.ReactToChatMessage;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="MessageId">The message.</param>
/// <param name="Kind">The kind.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record ReactToChatMessageCommand(Guid ChatId, Guid MessageId, ReactionKind Kind) : ICommand<Result<ChatMessageDto>>;
