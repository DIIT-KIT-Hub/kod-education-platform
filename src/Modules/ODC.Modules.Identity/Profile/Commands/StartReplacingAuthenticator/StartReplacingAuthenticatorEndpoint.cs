using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.StartReplacingAuthenticator;

/// <summary>
/// <c>POST /api/v1/profile/authenticator</c>.
/// </summary>
internal sealed class StartReplacingAuthenticatorEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync);

    /// <summary>
    /// Begins the replacement of the authenticator: the former second factor is confirmed and a new key made. Nothing of the
    /// account changes yet.
    /// </summary>
    /// <param name="proof">The current authenticator code, or a recovery code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new key with its QR code and the token to send back; 400 <c>code_invalid</c>; 429
    /// <c>too_many_attempts</c> while wrong codes lock the second factor.</returns>
    private static async Task<Results<Ok<AuthenticatorDraftDto>, ProblemHttpResult>> HandleAsync(
        AuthenticatorProofRequestDto proof,
        IRequestHandler<StartReplacingAuthenticatorCommand, Result<AuthenticatorDraftDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new StartReplacingAuthenticatorCommand(proof.Code), cancellationToken)).ToOk();
}
