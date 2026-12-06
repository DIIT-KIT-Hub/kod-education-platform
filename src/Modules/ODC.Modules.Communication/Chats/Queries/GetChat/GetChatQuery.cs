using ODC.Modules.Communication.Chats.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Queries.GetChat;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record GetChatQuery(Guid ChatId) : IQuery<Result<ChatDetailsDto>>;
