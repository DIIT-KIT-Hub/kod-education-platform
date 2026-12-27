using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.ExportResolutions;

/// <summary>
/// <c>POST /api/v1/resolutions/exports</c>.
/// </summary>
internal sealed class ExportResolutionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("exports", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .WorksWhileReadOnly("a read: an export");

    /// <summary>
    /// Writes a list of resolutions with its filters into a file (at most 10 000).
    /// </summary>
    /// <param name="export">The format and the filters.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        ResolutionExportRequestDto export,
        IRequestHandler<ExportResolutionsQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ExportResolutionsQuery(export.Format!.Value, export.Scope!.Value, export.State, export.Search), cancellationToken)).ToFile();
}
