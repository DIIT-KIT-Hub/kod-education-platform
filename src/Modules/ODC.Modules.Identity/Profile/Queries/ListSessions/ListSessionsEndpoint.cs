using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Queries.ListSessions;

/// <summary>
/// <c>GET /api/v1/profile/sessions</c>.
/// </summary>
internal sealed class ListSessionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the active sign-ins of the account.
    /// </summary>
    /// <param name="principal">The signed-in person.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sign-ins, the one active last first.</returns>
    private static async Task<Results<Ok<IReadOnlyList<ActiveSessionDto>>, ProblemHttpResult>> HandleAsync(
        ClaimsPrincipal principal,
        IRequestHandler<ListSessionsQuery, Result<IReadOnlyList<ActiveSessionDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListSessionsQuery(principal.SignInId ?? Guid.Empty), cancellationToken)).ToOk();
}
