using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.SendAuthenticatorCode;

/// <summary>
/// <c>POST /api/v1/auth/login/authenticator/email-code</c>.
/// </summary>
internal sealed class SendAuthenticatorCodeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("login/authenticator/email-code", HandleAsync)
            .AllowAnonymous()
            .WorksDuringMaintenance("the sign-in: the e-mailed code asked for before a new authenticator is connected");

    /// <summary>
    /// E-mails the code that lets the pending user connect a new authenticator after an administrator's reset (audit AUTH-02:
    /// the password alone is not enough then).
    /// </summary>
    /// <param name="previous">The token of the code the browser holds, if any: that code stays valid too.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The opaque token to send back with the code; 429 <c>too_many_codes</c>; 503 <c>email_unavailable</c>.</returns>
    private static async Task<Results<Ok<AuthenticatorCodeSentDto>, ProblemHttpResult>> HandleAsync(
        AuthenticatorCodeRequestDto previous,
        IRequestHandler<SendAuthenticatorCodeCommand, Result<AuthenticatorCodeSentDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SendAuthenticatorCodeCommand(previous.PreviousToken), cancellationToken)).ToOk();
}
