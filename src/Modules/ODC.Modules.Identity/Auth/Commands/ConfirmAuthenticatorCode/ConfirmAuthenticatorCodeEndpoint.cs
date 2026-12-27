using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.ConfirmAuthenticatorCode;

/// <summary>
/// <c>POST /api/v1/auth/login/authenticator/email-code/confirmation</c>.
/// </summary>
internal sealed class ConfirmAuthenticatorCodeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("login/authenticator/email-code/confirmation", HandleAsync)
            .AllowAnonymous()
            .WorksDuringMaintenance("the sign-in: the e-mailed code asked for before a new authenticator is connected");

    /// <summary>
    /// Checks the code e-mailed to the pending user: the authenticator can be connected in this browser from then on.
    /// </summary>
    /// <param name="confirmation">The token and the code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 <c>email_code_invalid</c> or <c>email_confirmation_invalid</c>; 429 <c>too_many_attempts</c>.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        AuthenticatorCodeConfirmationDto confirmation,
        IRequestHandler<ConfirmAuthenticatorCodeCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ConfirmAuthenticatorCodeCommand(confirmation.Token, confirmation.Code), cancellationToken)).ToNoContent();
}
