using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Counterparties.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyContacts;

/// <summary>
/// <c>GET /api/v1/counterparties/contacts</c>.
/// </summary>
internal sealed class ListCounterpartyContactsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("contacts", HandleAsync);

    /// <summary>
    /// Finds people of active counterparties who can be written to, at most 20.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="search">A part of a name, of an address or of the public code.</param>
    /// <returns>The contacts by counterparty.</returns>
    private static async Task<Ok<IReadOnlyList<CounterpartyContactOptionDto>>> HandleAsync(
        IRequestHandler<ListCounterpartyContactsQuery, IReadOnlyList<CounterpartyContactOptionDto>> handler,
        CancellationToken cancellationToken,
        string? search = null)
        => TypedResults.Ok(await handler.HandleAsync(new ListCounterpartyContactsQuery(search), cancellationToken));
}
