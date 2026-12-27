using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.CompleteSignIn;

/// <summary>
/// <c>POST /api/v1/auth/login/two-factor</c>.
/// </summary>
internal sealed class CompleteSignInWithAuthenticatorEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("login/two-factor", HandleAsync)
            .AllowAnonymous()
            .WorksDuringMaintenance("the sign-in: the second factor");

    /// <summary>
    /// Completes the sign-in with an authenticator code.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 when signed in.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        CodeRequestDto code,
        IRequestHandler<CompleteSignInWithAuthenticatorCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CompleteSignInWithAuthenticatorCommand(code.Code, code.RememberMe), cancellationToken)).ToNoContent();
}
