using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Endpoints;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.SignOut;

/// <summary>
/// <c>POST /api/v1/auth/logout</c> (also with an expired sign-in).
/// </summary>
internal sealed class SignOutEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => AuthApi.MapAuth(api).MapPost("logout", HandleAsync).AllowAnonymous();

    /// <summary>
    /// Signs out: revokes the refresh token family and removes the token cookies.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(IRequestHandler<SignOutCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SignOutCommand(), cancellationToken)).ToNoContent();
}
