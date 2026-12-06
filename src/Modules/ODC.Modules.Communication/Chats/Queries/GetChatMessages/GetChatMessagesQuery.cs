using ODC.Modules.Communication.Chats.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Queries.GetChatMessages;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="Before">The before.</param>
/// <param name="After">The after.</param>
/// <param name="Limit">The limit.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record GetChatMessagesQuery(Guid ChatId, long? Before, long? After, int Limit) : IQuery<Result<ChatMessagePageDto>>;
