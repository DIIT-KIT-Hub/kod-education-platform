using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Delivery.Commands.UpdateNotificationSettings;

/// <summary>
/// The request.
/// </summary>
/// <param name="Settings">The new settings.</param>
[NoPermission("The person's own settings: the handler changes only theirs.")]
public sealed record UpdateNotificationSettingsCommand(NotificationSettingsRequestDto Settings) : ICommand<Result>;
