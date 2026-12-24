using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Push.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Push.Commands.SubscribeToPush;

/// <summary>
/// <c>POST /api/v1/notifications/push</c>.
/// </summary>
internal sealed class SubscribeToPushEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("push", HandleAsync)
            .RequireRateLimiting(DeliveryRateLimitPolicies.PushChanges);

    /// <summary>
    /// Turns the notifications on in the browser that asks.
    /// </summary>
    /// <param name="subscription">The subscription the browser made.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 for an unknown push service or keys that are none, 409 for one browser too many, 503 when the server
    /// sends no such notifications.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        PushSubscriptionRequestDto subscription,
        IRequestHandler<SubscribeToPushCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SubscribeToPushCommand(subscription), cancellationToken)).ToNoContent();
}
