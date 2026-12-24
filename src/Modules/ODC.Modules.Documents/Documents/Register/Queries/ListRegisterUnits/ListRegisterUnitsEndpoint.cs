using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Register.Queries.ListRegisterUnits;

/// <summary>
/// <c>GET /api/v1/documents/filter-units</c>.
/// </summary>
internal sealed class ListRegisterUnitsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("filter-units", HandleAsync);

    /// <summary>
    /// Lists the units the documents visible to the current user are filed under, to filter the register by.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units in tree order.</returns>
    private static async Task<Ok<IReadOnlyList<UnitOptionDto>>> HandleAsync(
        IRequestHandler<ListRegisterUnitsQuery, IReadOnlyList<UnitOptionDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListRegisterUnitsQuery(), cancellationToken));
}
