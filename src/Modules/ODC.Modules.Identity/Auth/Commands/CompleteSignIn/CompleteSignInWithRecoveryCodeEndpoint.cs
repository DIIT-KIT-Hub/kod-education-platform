using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.CompleteSignIn;

/// <summary>
/// <c>POST /api/v1/auth/login/recovery</c>.
/// </summary>
internal sealed class CompleteSignInWithRecoveryCodeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("login/recovery", HandleAsync)
            .AllowAnonymous()
            .WorksDuringMaintenance("the sign-in: a recovery code instead of the second factor");

    /// <summary>
    /// Completes the sign-in with a one-time recovery code instead of the authenticator.
    /// </summary>
    /// <param name="code">The recovery code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 when signed in.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        CodeRequestDto code,
        IRequestHandler<CompleteSignInWithRecoveryCodeCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CompleteSignInWithRecoveryCodeCommand(code.Code), cancellationToken)).ToNoContent();
}
