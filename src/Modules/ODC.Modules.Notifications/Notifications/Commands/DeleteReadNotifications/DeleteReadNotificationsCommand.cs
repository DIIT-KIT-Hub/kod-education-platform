using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Notifications.Commands.DeleteReadNotifications;

/// <summary>
/// The request.
/// </summary>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record DeleteReadNotificationsCommand : ICommand<Result>;
