using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Telegram.Commands.UnlinkTelegram;

/// <summary>
/// The request.
/// </summary>
[NoPermission("The person's own chat.")]
public sealed record UnlinkTelegramCommand : ICommand<Result>;
