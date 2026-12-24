using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Push.Commands.RemovePushDevice;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The browser.</param>
[NoPermission("The person's own browser: anybody else's is not found.")]
public sealed record RemovePushDeviceCommand(Guid Id) : ICommand<Result>;
