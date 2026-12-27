using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Seals.Queries.ExportSealUses;

/// <summary>
/// <c>POST /api/v1/documents/seal-uses/exports</c>.
/// </summary>
internal sealed class ExportSealUsesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("exports", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .WorksWhileReadOnly("a read: an export");

    /// <summary>
    /// Writes the uses of the seal the filters select to an XLSX or CSV file.
    /// </summary>
    /// <param name="export">The format and the filters.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        SealUsesExportRequestDto export,
        IRequestHandler<ExportSealUsesQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ExportSealUsesQuery(export.Format!.Value, export.From, export.To, export.UserId), cancellationToken)).ToFile();
}
