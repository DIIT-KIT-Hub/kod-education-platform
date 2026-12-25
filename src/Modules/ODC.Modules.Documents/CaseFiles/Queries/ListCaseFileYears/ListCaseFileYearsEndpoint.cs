using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListCaseFileYears;

/// <summary>
/// <c>GET /api/v1/case-files/years</c>.
/// </summary>
internal sealed class ListCaseFileYearsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("years", HandleAsync);

    /// <summary>
    /// Lists the years that have a nomenclature.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The years.</returns>
    private static async Task<Ok<IReadOnlyList<int>>> HandleAsync(
        IRequestHandler<ListCaseFileYearsQuery, IReadOnlyList<int>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListCaseFileYearsQuery(), cancellationToken));
}
