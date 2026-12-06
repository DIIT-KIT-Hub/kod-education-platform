using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Endpoints;
using ODC.Modules.Identity.Auth.Queries.GetPendingSignIn;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.CompleteSignIn;

/// <summary>
/// <c>GET /api/v1/auth/login/pending</c>, <c>POST …/login/two-factor</c> and <c>POST …/login/recovery</c>.
/// </summary>
internal sealed class CompleteSignInEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var auth = AuthApi.MapAuth(api);
        auth.MapGet("login/pending", GetPendingAsync).AllowAnonymous();
        auth.MapPost("login/two-factor", CompleteWithAuthenticatorAsync).AllowAnonymous();
        auth.MapPost("login/recovery", CompleteWithRecoveryCodeAsync).AllowAnonymous();
    }

    /// <summary>
    /// Describes the sign-in waiting for the second factor.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The pending sign-in, or 401 when there is none.</returns>
    private static async Task<Results<Ok<PendingSignInResponseDto>, ProblemHttpResult>> GetPendingAsync(IRequestHandler<GetPendingSignInQuery, Result<PendingSignInResponseDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetPendingSignInQuery(), cancellationToken)).ToOk();

    /// <summary>
    /// Completes the sign-in with an authenticator code.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 when signed in.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> CompleteWithAuthenticatorAsync(CodeRequestDto code, IRequestHandler<CompleteSignInWithAuthenticatorCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CompleteSignInWithAuthenticatorCommand(code.Code, code.RememberMe), cancellationToken)).ToNoContent();

    /// <summary>
    /// Completes the sign-in with a one-time recovery code instead of the authenticator.
    /// </summary>
    /// <param name="code">The recovery code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 when signed in.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> CompleteWithRecoveryCodeAsync(CodeRequestDto code, IRequestHandler<CompleteSignInWithRecoveryCodeCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CompleteSignInWithRecoveryCodeCommand(code.Code), cancellationToken)).ToNoContent();
}
