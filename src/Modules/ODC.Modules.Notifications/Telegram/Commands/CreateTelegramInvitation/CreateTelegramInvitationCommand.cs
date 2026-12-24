using ODC.Modules.Notifications.Telegram.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Telegram.Commands.CreateTelegramInvitation;

/// <summary>
/// The request.
/// </summary>
[NoPermission("The code links a chat to the person's own account alone.")]
public sealed record CreateTelegramInvitationCommand : ICommand<Result<TelegramInvitationDto>>;
