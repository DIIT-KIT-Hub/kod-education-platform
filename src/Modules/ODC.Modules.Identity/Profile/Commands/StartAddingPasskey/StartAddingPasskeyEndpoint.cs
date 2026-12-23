using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Commands.StartAddingPasskey;

/// <summary>
/// <c>POST /api/v1/profile/passkeys/options</c>.
/// </summary>
internal sealed class StartAddingPasskeyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("options", HandleAsync);

    /// <summary>
    /// Begins adding a passkey after the authenticator code is confirmed: a valid session alone is not enough.
    /// </summary>
    /// <param name="stepUp">The authenticator code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to ask the browser for; the challenge is kept in an <c>HttpOnly</c> cookie for five minutes.</returns>
    private static async Task<Results<Ok<PasskeyOptionsDto>, ProblemHttpResult>> HandleAsync(
        StepUpRequestDto stepUp,
        IRequestHandler<StartAddingPasskeyCommand, Result<PasskeyOptionsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new StartAddingPasskeyCommand(stepUp.Code), cancellationToken)).ToOk();
}
