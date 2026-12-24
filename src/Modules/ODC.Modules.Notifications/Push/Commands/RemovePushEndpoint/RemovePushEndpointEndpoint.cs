using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Push.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Push.Commands.RemovePushEndpoint;

/// <summary>
/// <c>POST /api/v1/notifications/push/removals</c>.
/// </summary>
internal sealed class RemovePushEndpointEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("push/removals", HandleAsync)
            .RequireRateLimiting(DeliveryRateLimitPolicies.PushChanges);

    /// <summary>
    /// Turns the notifications off in the browser that asks, which knows its address and not its identifier: before a sign-out.
    /// </summary>
    /// <param name="removal">The browser. Its address goes in the body, so no log of a proxy keeps it.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, also when they were off already.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        PushRemovalRequestDto removal,
        IRequestHandler<RemovePushEndpointCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemovePushEndpointCommand(removal), cancellationToken)).ToNoContent();
}
