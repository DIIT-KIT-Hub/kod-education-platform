using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Registration.Queries.ListJournalUnits;

/// <summary>
/// <c>GET /api/v1/registration-journals/units</c>.
/// </summary>
internal sealed class ListJournalUnitsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("units", HandleAsync);

    /// <summary>
    /// Lists the units a journal may be limited to.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units in the order of the tree.</returns>
    private static async Task<Ok<IReadOnlyList<UnitOptionDto>>> HandleAsync(
        IRequestHandler<ListJournalUnitsQuery, IReadOnlyList<UnitOptionDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListJournalUnitsQuery(), cancellationToken));
}
