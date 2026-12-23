using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.ConfirmStepUp;

/// <summary>
/// <c>POST /api/v1/auth/step-up</c>.
/// </summary>
internal sealed class ConfirmStepUpEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync);

    /// <summary>
    /// Confirms with a code of the authenticator app.
    /// </summary>
    /// <param name="stepUp">The code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="principal">The signed-in person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204; 400 <c>code_invalid</c> for a wrong or used code; 429 <c>too_many_attempts</c> while wrong codes lock the
    /// second factor.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        StepUpRequestDto stepUp,
        IRequestHandler<ConfirmStepUpCommand, Result> handler,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ConfirmStepUpCommand(principal.SignInId ?? Guid.Empty, stepUp.Code), cancellationToken)).ToNoContent();
}
