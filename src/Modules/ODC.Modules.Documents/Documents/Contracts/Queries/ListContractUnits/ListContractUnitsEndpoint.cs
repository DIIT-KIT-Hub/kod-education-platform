using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.ListContractUnits;

/// <summary>
/// <c>GET /api/v1/contracts/units</c>.
/// </summary>
internal sealed class ListContractUnitsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("units", HandleAsync)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage);

    /// <summary>
    /// Lists the units the user may make responsible for a contract.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units.</returns>
    private static async Task<Ok<IReadOnlyList<UnitOptionDto>>> HandleAsync(
        IRequestHandler<ListContractUnitsQuery, IReadOnlyList<UnitOptionDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListContractUnitsQuery(), cancellationToken));
}
