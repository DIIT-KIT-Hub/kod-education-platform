using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.SignInWithPasskey;

/// <summary>
/// <c>POST /api/v1/auth/login/passkey</c>.
/// </summary>
internal sealed class SignInWithPasskeyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("login/passkey", HandleAsync)
            .AllowAnonymous()
            .WorksDuringMaintenance("the sign-in with a passkey");

    /// <summary>
    /// Signs in with a passkey: it replaces the password and the authenticator code.
    /// </summary>
    /// <param name="answer">The browser's answer.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 when signed in; 400 <c>passkey_failed</c> for every refusal.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        PasskeySignInRequestDto answer,
        IRequestHandler<SignInWithPasskeyCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SignInWithPasskeyCommand(answer.Credential, answer.RememberMe), cancellationToken)).ToNoContent();
}
