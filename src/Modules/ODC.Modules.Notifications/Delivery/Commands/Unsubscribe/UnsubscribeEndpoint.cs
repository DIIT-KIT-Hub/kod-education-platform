using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Notifications.Delivery.Dtos;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.Delivery.Commands.Unsubscribe;

/// <summary>
/// <c>POST /api/v1/notifications/unsubscribe</c>.
/// </summary>
internal sealed class UnsubscribeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("unsubscribe", HandleAsync)
            .AllowAnonymous()
            .WithMetadata(
                new WithoutSignInAttribute(),
                new WithoutAntiforgeryAttribute("A mail program posts it (RFC 8058) without cookies: the token of the e-mail is the only right it uses, and it can only stop e-mails."))
            .RequireRateLimiting(DeliveryRateLimitPolicies.Unsubscribe);

    /// <summary>
    /// Stops the e-mails about notifications a link names, without a sign-in: the button of the mail program (RFC 8058, whose
    /// form is not read) and the button of the cabinet's page.
    /// </summary>
    /// <param name="request">The token of the e-mail.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was stopped; 400 <c>unsubscribe_invalid</c> for a link that is changed or older than 90 days.</returns>
    private static async Task<Results<Ok<UnsubscribedDto>, ProblemHttpResult>> HandleAsync(
        [AsParameters] UnsubscribeRequestDto request,
        IRequestHandler<UnsubscribeCommand, Result<UnsubscribedDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UnsubscribeCommand(request.Token), cancellationToken)).ToOk();
}
