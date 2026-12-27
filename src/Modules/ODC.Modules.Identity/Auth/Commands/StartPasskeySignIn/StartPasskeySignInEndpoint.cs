using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.StartPasskeySignIn;

/// <summary>
/// <c>POST /api/v1/auth/login/passkey/options</c>.
/// </summary>
internal sealed class StartPasskeySignInEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("login/passkey/options", HandleAsync)
            .AllowAnonymous()
            .WorksDuringMaintenance("the sign-in with a passkey: its challenge");

    /// <summary>
    /// Begins a sign-in with a passkey.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to ask the browser for; the challenge is kept in an <c>HttpOnly</c> cookie for five minutes.</returns>
    private static async Task<Results<Ok<PasskeyOptionsDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<StartPasskeySignInCommand, Result<PasskeyOptionsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new StartPasskeySignInCommand(), cancellationToken)).ToOk();
}
