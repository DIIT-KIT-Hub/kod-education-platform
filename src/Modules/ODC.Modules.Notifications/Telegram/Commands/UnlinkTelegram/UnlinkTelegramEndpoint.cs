using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Telegram.Commands.UnlinkTelegram;

/// <summary>
/// <c>DELETE /api/v1/notifications/telegram/link</c>.
/// </summary>
internal sealed class UnlinkTelegramEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("telegram/link", HandleAsync)
            .RequireRateLimiting(DeliveryRateLimitPolicies.TelegramLinks);

    /// <summary>
    /// Disconnects the person's Telegram chat.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204, also when none was linked.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        IRequestHandler<UnlinkTelegramCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UnlinkTelegramCommand(), cancellationToken)).ToNoContent();
}
