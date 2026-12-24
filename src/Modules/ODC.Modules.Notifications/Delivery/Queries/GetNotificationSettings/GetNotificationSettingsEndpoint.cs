using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Delivery.Queries.GetNotificationSettings;

/// <summary>
/// <c>GET /api/v1/notifications/settings</c>.
/// </summary>
internal sealed class GetNotificationSettingsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("settings", HandleAsync);

    /// <summary>
    /// Returns how the person is told of notifications outside the cabinet.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The settings.</returns>
    private static async Task<Results<Ok<NotificationSettingsDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetNotificationSettingsQuery, Result<NotificationSettingsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetNotificationSettingsQuery(), cancellationToken)).ToOk();
}
