using ODC.Modules.Communication.Chats.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Commands.ForwardChatMessages;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="SourceChatId">The source chat.</param>
/// <param name="MessageIds">The message ids.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record ForwardChatMessagesCommand(Guid ChatId, Guid SourceChatId, IReadOnlyCollection<Guid> MessageIds) : ICommand<Result<IReadOnlyList<ChatMessageDto>>>;
