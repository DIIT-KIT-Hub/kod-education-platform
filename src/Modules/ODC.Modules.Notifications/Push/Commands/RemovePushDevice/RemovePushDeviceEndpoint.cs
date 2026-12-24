using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Push.Commands.RemovePushDevice;

/// <summary>
/// <c>DELETE /api/v1/notifications/push/{id}</c>.
/// </summary>
internal sealed class RemovePushDeviceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("push/{id:guid}", HandleAsync)
            .RequireRateLimiting(DeliveryRateLimitPolicies.PushChanges);

    /// <summary>
    /// Turns the notifications off in one of the person's browsers.
    /// </summary>
    /// <param name="id">The browser.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 404 for another person's.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<RemovePushDeviceCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemovePushDeviceCommand(id), cancellationToken)).ToNoContent();
}
