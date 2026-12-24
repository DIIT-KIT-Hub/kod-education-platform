using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Push.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Push.Commands.TestPush;

/// <summary>
/// <c>POST /api/v1/notifications/push/test</c>.
/// </summary>
internal sealed class TestPushEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("push/test", HandleAsync)
            .RequireRateLimiting(DeliveryRateLimitPolicies.PushTests);

    /// <summary>
    /// Sends a test notification to every browser of the person.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many took it; 503 when the server sends no such notifications.</returns>
    private static async Task<Results<Ok<PushTestResultDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<TestPushCommand, Result<PushTestResultDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new TestPushCommand(), cancellationToken)).ToOk();
}
