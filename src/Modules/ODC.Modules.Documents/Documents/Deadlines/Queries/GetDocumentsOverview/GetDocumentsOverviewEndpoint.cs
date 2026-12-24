using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Deadlines.Queries.GetDocumentsOverview;

/// <summary>
/// <c>GET /api/v1/documents/overview</c>.
/// </summary>
internal sealed class GetDocumentsOverviewEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("overview", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .RequirePermission(Permissions.Documents.Manage);

    /// <summary>
    /// Sums up the documents of the organizations the user manages documents in.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="days">The period of the finished documents: 30 (the default), 90 or 365 days.</param>
    /// <returns>The figures.</returns>
    private static async Task<Results<Ok<DocumentsOverviewDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetDocumentsOverviewQuery, Result<DocumentsOverviewDto>> handler,
        CancellationToken cancellationToken,
        int days = GetDocumentsOverviewHandler.DefaultDays)
        => (await handler.HandleAsync(new GetDocumentsOverviewQuery(days), cancellationToken)).ToOk();
}
