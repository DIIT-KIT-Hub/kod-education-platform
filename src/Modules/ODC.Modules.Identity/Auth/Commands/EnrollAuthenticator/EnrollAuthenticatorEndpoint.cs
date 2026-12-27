using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.EnrollAuthenticator;

/// <summary>
/// <c>POST /api/v1/auth/login/authenticator</c>.
/// </summary>
internal sealed class EnrollAuthenticatorEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("login/authenticator", HandleAsync)
            .AllowAnonymous()
            .WorksDuringMaintenance("the sign-in: it is not finished without an authenticator");

    /// <summary>
    /// Verifies the first authenticator code, enables two-factor authentication, issues recovery codes and signs in.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The recovery codes, shown once.</returns>
    private static async Task<Results<Ok<RecoveryCodesResponseDto>, ProblemHttpResult>> HandleAsync(
        CodeRequestDto code,
        IRequestHandler<EnrollAuthenticatorCommand, Result<RecoveryCodesResponseDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new EnrollAuthenticatorCommand(code.Code, code.RememberMe), cancellationToken)).ToOk();
}
