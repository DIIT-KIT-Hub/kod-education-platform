using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.ExportContracts;

/// <summary>
/// <c>POST /api/v1/contracts/exports</c>.
/// </summary>
internal sealed class ExportContractsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("exports", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .WorksWhileReadOnly("a read: an export");

    /// <summary>
    /// Exports the contracts of the register the current user sees (at most 10 000; more answers 400
    /// <c>export_too_large</c>).
    /// </summary>
    /// <param name="export">The format, the filters and the sorting.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        ContractExportRequestDto export,
        IRequestHandler<ExportContractsQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ExportContractsQuery(export.ToFilter(), export.Format!.Value), cancellationToken)).ToFile();
}
