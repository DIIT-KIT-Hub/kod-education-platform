using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Structure.Units.Dtos;
using ODC.Modules.People.Structure.Units.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.Units.Queries.GetUnitTree;

/// <summary>
/// <c>GET /api/v1/organization-units</c>.
/// </summary>
internal sealed class GetUnitTreeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapUnits().MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Gets the organization tree.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="includeInactive">Whether inactive units are included.</param>
    /// <returns>The top-level organizations with their subtrees.</returns>
    private static async Task<Results<Ok<IReadOnlyList<UnitTreeNodeDto>>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetUnitTreeQuery, Result<IReadOnlyList<UnitTreeNodeDto>>> handler,
        CancellationToken cancellationToken,
        bool includeInactive = false)
        => (await handler.HandleAsync(new GetUnitTreeQuery(includeInactive), cancellationToken)).ToOk();
}
