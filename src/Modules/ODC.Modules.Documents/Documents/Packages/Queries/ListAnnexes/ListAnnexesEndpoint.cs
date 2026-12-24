using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Packages.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Queries.ListAnnexes;

/// <summary>
/// <c>GET /api/v1/documents/{id}/annexes</c>.
/// </summary>
internal sealed class ListAnnexesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet("{id:guid}/annexes", HandleAsync);

    /// <summary>
    /// Lists the annexes of a document in their order, with how far each one is signed.
    /// </summary>
    /// <param name="id">The main document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The annexes.</returns>
    private static async Task<Results<Ok<IReadOnlyList<AnnexDto>>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<ListAnnexesQuery, Result<IReadOnlyList<AnnexDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListAnnexesQuery(id), cancellationToken)).ToOk();
}
