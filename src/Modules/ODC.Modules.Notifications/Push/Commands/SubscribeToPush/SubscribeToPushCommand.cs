using ODC.Modules.Notifications.Push.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Notifications.Push.Commands.SubscribeToPush;

/// <summary>
/// The request.
/// </summary>
/// <param name="Subscription">The subscription of the browser.</param>
[NoPermission("The person's own browser: the handler adds it to their account alone.")]
public sealed record SubscribeToPushCommand(PushSubscriptionRequestDto Subscription) : ICommand<Result>;
