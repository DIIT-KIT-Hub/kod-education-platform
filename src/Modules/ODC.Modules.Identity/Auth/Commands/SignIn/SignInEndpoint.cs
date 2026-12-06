using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Endpoints;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.SignIn;

/// <summary>
/// <c>POST /api/v1/auth/login</c>.
/// </summary>
internal sealed class SignInEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => AuthApi.MapAuth(api).MapPost("login", HandleAsync).AllowAnonymous();

    /// <summary>
    /// Verifies the e-mail and password.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The next step.</returns>
    private static async Task<Results<Ok<LoginResponseDto>, ProblemHttpResult>> HandleAsync(LoginRequestDto credentials, IRequestHandler<SignInCommand, Result<LoginResponseDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SignInCommand(credentials.Email, credentials.Password, credentials.RememberMe), cancellationToken)).ToOk();
}
