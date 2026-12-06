using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Commands.RenameChat;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="Title">The title.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record RenameChatCommand(Guid ChatId, string? Title) : ICommand<Result>;
