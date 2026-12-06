using ODC.Modules.Communication.Chats.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Queries.ListChats;

/// <summary>
/// The request.
/// </summary>
[RequirePermission(Permissions.Chats.Use)]
public sealed record ListChatsQuery : IQuery<IReadOnlyList<ChatSummaryDto>>;
