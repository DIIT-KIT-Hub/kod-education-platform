using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.SignerGroups.Queries.SearchRouteAddressees;

/// <summary>
/// <c>GET /api/v1/route-addressees</c>.
/// </summary>
internal sealed class SearchRouteAddresseesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .RequireRateLimiting(RateLimitPolicies.PeopleSearch);

    /// <summary>
    /// Finds the positions (a role in a unit somebody holds) and the groups to address a step of a route to.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">A part of the name, two letters at least.</param>
    /// <returns>The groups first, then the positions.</returns>
    private static async Task<Ok<IReadOnlyList<RouteAddresseeDto>>> HandleAsync(
        IRequestHandler<SearchRouteAddresseesQuery, IReadOnlyList<RouteAddresseeDto>> handler,
        CancellationToken cancellationToken,
        string? term = null)
        => TypedResults.Ok(await handler.HandleAsync(new SearchRouteAddresseesQuery(term), cancellationToken));
}
