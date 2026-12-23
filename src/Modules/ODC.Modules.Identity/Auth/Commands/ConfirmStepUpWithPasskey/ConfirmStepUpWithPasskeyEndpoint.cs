using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.ConfirmStepUpWithPasskey;

/// <summary>
/// <c>POST /api/v1/auth/step-up/passkey</c>.
/// </summary>
internal sealed class ConfirmStepUpWithPasskeyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("passkey", HandleAsync);

    /// <summary>
    /// Confirms with a passkey.
    /// </summary>
    /// <param name="answer">The browser's answer.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="principal">The signed-in person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 <c>passkey_failed</c> for every refusal.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        PasskeyStepUpRequestDto answer,
        IRequestHandler<ConfirmStepUpWithPasskeyCommand, Result> handler,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ConfirmStepUpWithPasskeyCommand(principal.SignInId ?? Guid.Empty, answer.Credential), cancellationToken)).ToNoContent();
}
