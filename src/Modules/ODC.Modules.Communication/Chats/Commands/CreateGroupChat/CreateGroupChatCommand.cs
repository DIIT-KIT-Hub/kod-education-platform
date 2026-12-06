using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Commands.CreateGroupChat;

/// <summary>
/// The request.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="MemberIds">The member ids.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record CreateGroupChatCommand(string? Title, IReadOnlyCollection<Guid> MemberIds) : ICommand<Result<Guid>>;
