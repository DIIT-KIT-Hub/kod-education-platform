using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Delivery.Commands.UpdateNotificationSettings;

/// <summary>
/// <c>PUT /api/v1/notifications/settings</c>.
/// </summary>
internal sealed class UpdateNotificationSettingsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("settings", HandleAsync)
            .RequireRateLimiting(DeliveryRateLimitPolicies.Settings);

    /// <summary>
    /// Replaces how the person is told of notifications outside the cabinet.
    /// </summary>
    /// <param name="settings">The new settings, all of them.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 for a field left out or an hour that is none; 409 <c>concurrency</c> when the settings changed since they
    /// were shown.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        NotificationSettingsRequestDto settings,
        IRequestHandler<UpdateNotificationSettingsCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateNotificationSettingsCommand(settings), cancellationToken)).ToNoContent();
}
