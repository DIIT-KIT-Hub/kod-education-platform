using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Commands.OpenDirectChat;

/// <summary>
/// The request.
/// </summary>
/// <param name="UserId">The user.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record OpenDirectChatCommand(Guid UserId) : ICommand<Result<Guid>>;
