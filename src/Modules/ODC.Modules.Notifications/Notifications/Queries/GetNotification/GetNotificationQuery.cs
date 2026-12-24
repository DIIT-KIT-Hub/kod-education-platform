using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Notifications.Queries.GetNotification;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The notification.</param>
[NoPermission("The person's own notifications: anybody else's is not found.")]
public sealed record GetNotificationQuery(Guid Id) : IQuery<Result<NotificationDto>>;
