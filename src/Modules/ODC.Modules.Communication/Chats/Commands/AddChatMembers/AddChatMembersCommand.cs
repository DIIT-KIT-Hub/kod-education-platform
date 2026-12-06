using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Commands.AddChatMembers;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="UserIds">The user ids.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record AddChatMembersCommand(Guid ChatId, IReadOnlyCollection<Guid> UserIds) : ICommand<Result>;
