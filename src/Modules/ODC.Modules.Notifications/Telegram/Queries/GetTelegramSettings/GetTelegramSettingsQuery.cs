using ODC.Modules.Notifications.Telegram.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Telegram.Queries.GetTelegramSettings;

/// <summary>
/// The request.
/// </summary>
[NoPermission("The person's own chat.")]
public sealed record GetTelegramSettingsQuery : IQuery<Result<TelegramSettingsDto>>;
