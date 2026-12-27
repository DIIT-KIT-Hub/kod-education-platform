using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Queries.GetSession;

/// <summary>
/// <c>GET /api/v1/auth/session</c>.
/// </summary>
internal sealed class GetSessionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("session", HandleAsync)
            .WorksDuringMaintenance("when the sign-in ends: a maintenance ends nobody's sign-in");

    /// <summary>
    /// Tells how long the sign-in of this browser still lasts. Asking does not prolong it, and neither does any other
    /// request: only what the person does (<c>PUT /api/v1/auth/session/activity</c>).
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="principal">The signed-in person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The time left.</returns>
    private static async Task<Results<Ok<SessionDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetSessionQuery, Result<SessionDto>> handler,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetSessionQuery(principal.SignInId ?? Guid.Empty), cancellationToken)).ToOk();
}
