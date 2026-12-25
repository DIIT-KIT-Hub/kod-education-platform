using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Documents.Seals.Queries.ListSealUsers;

/// <summary>
/// <c>GET /api/v1/documents/seal-uses/people</c>.
/// </summary>
internal sealed class ListSealUsersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet("people", HandleAsync);

    /// <summary>
    /// Lists the people who put the seal, to filter the journal by.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people by their names.</returns>
    private static async Task<Ok<IReadOnlyList<DocumentPersonDto>>> HandleAsync(
        IRequestHandler<ListSealUsersQuery, IReadOnlyList<DocumentPersonDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListSealUsersQuery(), cancellationToken));
}
