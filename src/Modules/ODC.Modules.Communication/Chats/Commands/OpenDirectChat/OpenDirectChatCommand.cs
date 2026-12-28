using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Commands.OpenDirectChat;

/// <summary>
/// The request.
/// </summary>
/// <param name="UserId">The user.</param>
/// <param name="Email">The whole e-mail address the person was found by, when a guest begins a chat with somebody they share none with.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record OpenDirectChatCommand(Guid UserId, string? Email = null) : ICommand<Result<Guid>>;
