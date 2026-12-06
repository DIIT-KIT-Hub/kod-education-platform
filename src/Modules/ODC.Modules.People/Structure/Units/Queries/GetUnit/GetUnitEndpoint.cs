using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Structure.Units.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.Units.Queries.GetUnit;

/// <summary>
/// <c>GET /api/v1/organization-units/{id}</c>.
/// </summary>
internal sealed class GetUnitEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapUnits().MapGet("{id:guid}", HandleAsync);

    /// <summary>
    /// Gets a unit.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The unit.</returns>
    private static async Task<Results<Ok<UnitDetailsDto>, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<GetUnitQuery, Result<UnitDetailsDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetUnitQuery(id), cancellationToken)).ToOk();
}
