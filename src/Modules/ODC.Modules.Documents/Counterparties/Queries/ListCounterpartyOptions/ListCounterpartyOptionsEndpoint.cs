using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyOptions;

/// <summary>
/// <c>GET /api/v1/counterparties/options</c>.
/// </summary>
internal sealed class ListCounterpartyOptionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("options", HandleAsync);

    /// <summary>
    /// Finds active counterparties for a picker, at most 20.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="search">A part of a name or of the public code.</param>
    /// <returns>The counterparties by name.</returns>
    private static async Task<Ok<IReadOnlyList<CounterpartyOptionDto>>> HandleAsync(
        IRequestHandler<ListCounterpartyOptionsQuery, IReadOnlyList<CounterpartyOptionDto>> handler,
        CancellationToken cancellationToken,
        string? search = null)
        => TypedResults.Ok(await handler.HandleAsync(new ListCounterpartyOptionsQuery(search), cancellationToken));
}
