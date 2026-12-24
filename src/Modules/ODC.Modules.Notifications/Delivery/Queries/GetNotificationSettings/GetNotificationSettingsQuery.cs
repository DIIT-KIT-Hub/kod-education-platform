using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Delivery.Queries.GetNotificationSettings;

/// <summary>
/// The request.
/// </summary>
[NoPermission("The person's own settings: the handler reads only theirs.")]
public sealed record GetNotificationSettingsQuery : IQuery<Result<NotificationSettingsDto>>;
