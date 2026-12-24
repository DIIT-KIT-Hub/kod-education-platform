using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Push.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Push.Queries.GetPushSettings;

/// <summary>
/// <c>GET /api/v1/notifications/push</c>.
/// </summary>
internal sealed class GetPushSettingsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("push", HandleAsync);

    /// <summary>
    /// The key a browser subscribes with and the browsers the notifications are turned on in.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The settings.</returns>
    private static async Task<Results<Ok<PushSettingsDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetPushSettingsQuery, Result<PushSettingsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetPushSettingsQuery(), cancellationToken)).ToOk();
}
