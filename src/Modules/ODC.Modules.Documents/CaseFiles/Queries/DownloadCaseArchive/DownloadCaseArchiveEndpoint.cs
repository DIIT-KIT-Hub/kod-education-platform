using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Queries.DownloadCaseArchive;

/// <summary>
/// <c>GET /api/v1/case-files/{id}/archive</c>.
/// </summary>
internal sealed class DownloadCaseArchiveEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/archive", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .WithLongAnswer();

    /// <summary>
    /// Downloads a case as a ZIP: the documents, their signatures, the protocols, the inventory and a manifest with the
    /// digests (403 <c>casefile_documents_hidden</c> when the user does not see every document of it).
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The package.</returns>
    private static async Task<Results<PushStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DownloadCaseArchiveQuery, Result<CaseArchiveDownload>> handler,
        CancellationToken cancellationToken)
    {
        var found = await handler.HandleAsync(new DownloadCaseArchiveQuery(id), cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error.ToProblem();
        }

        var package = found.Value;
        return TypedResults.Stream(output => package.WriteAsync(output, cancellationToken), "application/zip", package.FileName);
    }
}
