using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Notifications.Commands.DeleteNotification;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The notification.</param>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record DeleteNotificationCommand(Guid Id) : ICommand<Result>;
