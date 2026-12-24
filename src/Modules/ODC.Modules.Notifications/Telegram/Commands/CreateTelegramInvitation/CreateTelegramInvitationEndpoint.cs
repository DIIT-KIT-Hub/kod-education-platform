using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Telegram.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Telegram.Commands.CreateTelegramInvitation;

/// <summary>
/// <c>POST /api/v1/notifications/telegram/link</c>.
/// </summary>
internal sealed class CreateTelegramInvitationEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("telegram/link", HandleAsync)
            .RequireRateLimiting(DeliveryRateLimitPolicies.TelegramLinks);

    /// <summary>
    /// Makes the link that opens the bot and links the chat to the person's account; the one made before stops working.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The link; 503 when the server has no bot.</returns>
    private static async Task<Results<Ok<TelegramInvitationDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<CreateTelegramInvitationCommand, Result<TelegramInvitationDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateTelegramInvitationCommand(), cancellationToken)).ToOk();
}
