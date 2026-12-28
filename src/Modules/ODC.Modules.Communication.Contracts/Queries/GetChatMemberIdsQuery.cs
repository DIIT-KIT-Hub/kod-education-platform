using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Contracts.Queries;

/// <summary>
/// Asks who hears of a chat now: its active members who may use the chats in the organization and its admitted guests. The
/// answer is <see langword="null"/> when the current user is none of them.
/// </summary>
/// <param name="ChatId">The chat.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record GetChatMemberIdsQuery(Guid ChatId) : IQuery<IReadOnlyList<Guid>?>;
