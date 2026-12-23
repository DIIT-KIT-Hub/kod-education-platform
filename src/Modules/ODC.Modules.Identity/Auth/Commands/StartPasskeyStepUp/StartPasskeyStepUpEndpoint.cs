using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.StartPasskeyStepUp;

/// <summary>
/// <c>POST /api/v1/auth/step-up/passkey/options</c>.
/// </summary>
internal sealed class StartPasskeyStepUpEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("passkey/options", HandleAsync);

    /// <summary>
    /// Begins a confirmation with one of the person's passkeys.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What to ask the browser for; the challenge is kept in an <c>HttpOnly</c> cookie for five minutes.</returns>
    private static async Task<Results<Ok<PasskeyOptionsDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<StartPasskeyStepUpCommand, Result<PasskeyOptionsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new StartPasskeyStepUpCommand(), cancellationToken)).ToOk();
}
