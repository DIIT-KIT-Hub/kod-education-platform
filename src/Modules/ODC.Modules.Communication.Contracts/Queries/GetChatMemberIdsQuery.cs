using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Contracts.Queries;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record GetChatMemberIdsQuery(Guid ChatId) : IQuery<IReadOnlyList<Guid>?>;
