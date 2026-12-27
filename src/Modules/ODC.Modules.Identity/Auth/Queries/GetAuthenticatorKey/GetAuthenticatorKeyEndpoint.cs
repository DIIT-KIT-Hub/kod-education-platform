using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Queries.GetAuthenticatorKey;

/// <summary>
/// <c>GET /api/v1/auth/login/authenticator</c>.
/// </summary>
internal sealed class GetAuthenticatorKeyEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("login/authenticator", HandleAsync)
            .AllowAnonymous()
            .WorksDuringMaintenance("the sign-in: the key of an authenticator that has to be connected to finish it");

    /// <summary>
    /// Creates the authenticator key of the pending user (once) with its QR code.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key; 403 <c>email_code_required</c> after an administrator's reset, until the code e-mailed to the
    /// account's address is entered.</returns>
    private static async Task<Results<Ok<AuthenticatorSetupResponseDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetAuthenticatorKeyQuery, Result<AuthenticatorSetupResponseDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAuthenticatorKeyQuery(), cancellationToken)).ToOk();
}
