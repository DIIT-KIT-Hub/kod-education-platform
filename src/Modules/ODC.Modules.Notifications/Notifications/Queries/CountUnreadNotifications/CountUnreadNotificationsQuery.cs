using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;

/// <summary>
/// The request.
/// </summary>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record CountUnreadNotificationsQuery : IQuery<int>;
