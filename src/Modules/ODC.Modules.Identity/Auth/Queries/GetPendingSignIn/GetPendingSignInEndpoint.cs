using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Queries.GetPendingSignIn;

/// <summary>
/// <c>GET /api/v1/auth/login/pending</c>.
/// </summary>
internal sealed class GetPendingSignInEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("login/pending", HandleAsync)
            .AllowAnonymous()
            .WorksDuringMaintenance("the sign-in: what the page asks for next");

    /// <summary>
    /// Describes the sign-in waiting for the second factor.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The pending sign-in, or 401 when there is none.</returns>
    private static async Task<Results<Ok<PendingSignInResponseDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetPendingSignInQuery, Result<PendingSignInResponseDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetPendingSignInQuery(), cancellationToken)).ToOk();
}
