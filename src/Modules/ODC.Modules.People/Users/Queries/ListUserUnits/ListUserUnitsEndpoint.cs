using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Structure.Units.Queries.ListUnitOptions;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.People.Users.Queries.ListUserUnits;

/// <summary>
/// <c>GET /api/v1/users/units</c>.
/// </summary>
internal sealed class ListUserUnitsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("units", HandleAsync);

    /// <summary>
    /// Lists the units of the user filters (organizations the user sees) or of the position editor (organizations the
    /// user manages), in tree order.
    /// </summary>
    /// <param name="units">Lists the units of a permission scope.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="manage">Whether the units of the position editor are listed.</param>
    /// <returns>The units.</returns>
    private static async Task<Ok<IReadOnlyList<UnitOptionDto>>> HandleAsync(
        IRequestHandler<ListUnitOptionsQuery, IReadOnlyList<UnitOptionDto>> units,
        CancellationToken cancellationToken,
        bool manage = false)
        => TypedResults.Ok(await units.HandleAsync(new ListUnitOptionsQuery(manage ? Permissions.Users.Manage : Permissions.Users.View), cancellationToken));
}
