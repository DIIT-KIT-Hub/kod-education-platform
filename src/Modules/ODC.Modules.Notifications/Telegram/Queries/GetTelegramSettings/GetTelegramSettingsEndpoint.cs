using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Telegram.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Telegram.Queries.GetTelegramSettings;

/// <summary>
/// <c>GET /api/v1/notifications/telegram</c>.
/// </summary>
internal sealed class GetTelegramSettingsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("telegram", HandleAsync);

    /// <summary>
    /// The bot of the cabinet and whether the person linked their chat with it.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The settings.</returns>
    private static async Task<Results<Ok<TelegramSettingsDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetTelegramSettingsQuery, Result<TelegramSettingsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetTelegramSettingsQuery(), cancellationToken)).ToOk();
}
