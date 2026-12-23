using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.UnitTypes.Queries.GetUnitType;

/// <summary>
/// <c>GET /api/v1/unit-types/{id}</c>.
/// </summary>
internal sealed class GetUnitTypeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// Gets a unit type.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The type.</returns>
    private static async Task<Results<Ok<UnitTypeItemDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<GetUnitTypeQuery, Result<UnitTypeItemDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetUnitTypeQuery(id), cancellationToken)).ToOk();
}
