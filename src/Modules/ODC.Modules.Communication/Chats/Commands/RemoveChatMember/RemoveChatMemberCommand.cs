using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Commands.RemoveChatMember;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="UserId">The user.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record RemoveChatMemberCommand(Guid ChatId, Guid UserId) : ICommand<Result>;
