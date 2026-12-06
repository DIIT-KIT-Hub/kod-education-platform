using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Endpoints;
using ODC.Modules.Identity.Auth.Queries.GetAuthenticatorKey;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.EnrollAuthenticator;

/// <summary>
/// <c>GET</c> and <c>POST /api/v1/auth/login/authenticator</c>.
/// </summary>
internal sealed class EnrollAuthenticatorEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var auth = AuthApi.MapAuth(api);
        auth.MapGet("login/authenticator", GetKeyAsync).AllowAnonymous();
        auth.MapPost("login/authenticator", HandleAsync).AllowAnonymous();
    }

    /// <summary>
    /// Creates the authenticator key of the pending user (once) with its QR code.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key.</returns>
    private static async Task<Results<Ok<AuthenticatorSetupResponseDto>, ProblemHttpResult>> GetKeyAsync(IRequestHandler<GetAuthenticatorKeyQuery, Result<AuthenticatorSetupResponseDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAuthenticatorKeyQuery(), cancellationToken)).ToOk();

    /// <summary>
    /// Verifies the first authenticator code, enables two-factor authentication, issues recovery codes and signs in.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The recovery codes, shown once.</returns>
    private static async Task<Results<Ok<RecoveryCodesResponseDto>, ProblemHttpResult>> HandleAsync(CodeRequestDto code, IRequestHandler<EnrollAuthenticatorCommand, Result<RecoveryCodesResponseDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EnrollAuthenticatorCommand(code.Code, code.RememberMe), cancellationToken)).ToOk();
}
