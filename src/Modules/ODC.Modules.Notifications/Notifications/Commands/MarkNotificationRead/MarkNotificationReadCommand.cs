using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Notifications.Commands.MarkNotificationRead;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The notification.</param>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record MarkNotificationReadCommand(Guid Id) : ICommand<Result>;
