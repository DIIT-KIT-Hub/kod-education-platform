using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListCaseFileUnits;

/// <summary>
/// <c>GET /api/v1/case-files/units</c>.
/// </summary>
internal sealed class ListCaseFileUnitsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("units", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles);

    /// <summary>
    /// Lists the units a case may be given to.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units.</returns>
    private static async Task<Ok<IReadOnlyList<UnitOptionDto>>> HandleAsync(
        IRequestHandler<ListCaseFileUnitsQuery, IReadOnlyList<UnitOptionDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListCaseFileUnitsQuery(), cancellationToken));
}
