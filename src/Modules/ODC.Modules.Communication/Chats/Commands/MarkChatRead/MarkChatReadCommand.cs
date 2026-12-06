using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats.Commands.MarkChatRead;

/// <summary>
/// The request.
/// </summary>
/// <param name="ChatId">The chat.</param>
/// <param name="Sequence">The sequence.</param>
[RequirePermission(Permissions.Chats.Use)]
public sealed record MarkChatReadCommand(Guid ChatId, long Sequence) : ICommand<Result>;
