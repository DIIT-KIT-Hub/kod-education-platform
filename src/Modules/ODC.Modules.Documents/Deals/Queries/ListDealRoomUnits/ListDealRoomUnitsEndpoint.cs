using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomUnits;

/// <summary>
/// <c>GET /api/v1/deal-rooms/units</c>.
/// </summary>
internal sealed class ListDealRoomUnitsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("units", HandleAsync)
            .RequirePermission(Permissions.Deals.Manage);

    /// <summary>
    /// Gets the units the user may open a deal room in, as a tree in the order of the structure.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units.</returns>
    private static async Task<Ok<IReadOnlyList<UnitOptionDto>>> HandleAsync(
        IRequestHandler<ListDealRoomUnitsQuery, IReadOnlyList<UnitOptionDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListDealRoomUnitsQuery(), cancellationToken));
}
