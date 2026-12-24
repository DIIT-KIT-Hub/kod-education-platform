using ODC.Modules.Notifications.Push.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Push.Commands.TestPush;

/// <summary>
/// The request.
/// </summary>
[NoPermission("A test message to the person's own browsers.")]
public sealed record TestPushCommand : ICommand<Result<PushTestResultDto>>;
