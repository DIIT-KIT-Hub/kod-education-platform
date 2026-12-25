using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListIntegrityChecks;

/// <summary>
/// <c>GET /api/v1/document-integrity</c>.
/// </summary>
internal sealed class ListIntegrityChecksEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the filed documents whose files failed a check or, with <c>months</c>, whose signatures lose their
    /// verifiability within them.
    /// </summary>
    /// <param name="query">The period and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The report.</returns>
    private static async Task<Ok<IntegrityReportDto>> HandleAsync(
        [AsParameters] ListIntegrityChecksQuery query,
        IRequestHandler<ListIntegrityChecksQuery, IntegrityReportDto> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(query, cancellationToken));
}
