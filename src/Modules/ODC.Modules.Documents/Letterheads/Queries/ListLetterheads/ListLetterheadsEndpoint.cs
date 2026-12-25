using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Letterheads.Queries.ListLetterheads;

/// <summary>
/// <c>GET /api/v1/letterheads</c>.
/// </summary>
internal sealed class ListLetterheadsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the letterheads with the types that print on them.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The letterheads by name.</returns>
    private static async Task<Ok<IReadOnlyList<LetterheadDto>>> HandleAsync(
        IRequestHandler<ListLetterheadsQuery, IReadOnlyList<LetterheadDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListLetterheadsQuery(), cancellationToken));
}
