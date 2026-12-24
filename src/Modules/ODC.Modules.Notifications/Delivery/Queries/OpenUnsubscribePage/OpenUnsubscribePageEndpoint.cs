using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;

namespace ODC.Modules.Notifications.Delivery.Queries.OpenUnsubscribePage;

/// <summary>
/// <c>GET /api/v1/notifications/unsubscribe</c>.
/// </summary>
internal sealed class OpenUnsubscribePageEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("unsubscribe", Handle)
            .AllowAnonymous()
            .WithMetadata(new WithoutSignInAttribute())
            .RequireRateLimiting(DeliveryRateLimitPolicies.Unsubscribe);

    /// <summary>
    /// Leads whoever opened the address of an e-mail's header in a browser to the page with the button. It reads nothing of the
    /// token and changes nothing: programs that check links open them too.
    /// </summary>
    /// <param name="request">The token.</param>
    /// <returns>A redirect to the page of the client.</returns>
    private static RedirectHttpResult Handle([AsParameters] UnsubscribeRequestDto request)
        => TypedResults.LocalRedirect($"{NotificationEmailComposer.UnsubscribePath}#token={Uri.EscapeDataString(request.Token ?? string.Empty)}");
}
