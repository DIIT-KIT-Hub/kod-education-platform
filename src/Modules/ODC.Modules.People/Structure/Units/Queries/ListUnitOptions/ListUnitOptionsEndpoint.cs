using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Contracts.Queries;
using ODC.Modules.People.Structure.Units.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Models;

namespace ODC.Modules.People.Structure.Units.Queries.ListUnitOptions;

/// <summary>
/// <c>GET /api/v1/organization-units/options</c>.
/// </summary>
internal sealed class ListUnitOptionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapUnits().MapGet("options", HandleAsync).RequirePermission(Permissions.Structure.Manage);

    /// <summary>
    /// Lists the units whose structure the user manages, in tree order (parents for new units, organization filters).
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units.</returns>
    private static async Task<Ok<IReadOnlyList<UnitOptionDto>>> HandleAsync(IRequestHandler<ListUnitOptionsQuery, IReadOnlyList<UnitOptionDto>> handler, CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListUnitOptionsQuery(Permissions.Structure.Manage), cancellationToken));
}
