using ODC.Modules.Notifications.Push.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Push.Commands.RemovePushEndpoint;

/// <summary>
/// The request.
/// </summary>
/// <param name="Removal">The browser, as it knows itself.</param>
[NoPermission("The person's own browser: the handler forgets it only in their account.")]
public sealed record RemovePushEndpointCommand(PushRemovalRequestDto Removal) : ICommand<Result>;
