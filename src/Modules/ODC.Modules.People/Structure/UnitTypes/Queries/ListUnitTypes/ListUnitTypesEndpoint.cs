using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.Modules.People.Structure.UnitTypes.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.UnitTypes.Queries.ListUnitTypes;

/// <summary>
/// <c>GET /api/v1/unit-types</c>.
/// </summary>
internal sealed class ListUnitTypesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapUnitTypes().MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the unit types with their usage.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The types in display order.</returns>
    private static async Task<Results<Ok<IReadOnlyList<UnitTypeItemDto>>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<ListUnitTypesQuery, Result<IReadOnlyList<UnitTypeItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListUnitTypesQuery(), cancellationToken)).ToOk();
}
