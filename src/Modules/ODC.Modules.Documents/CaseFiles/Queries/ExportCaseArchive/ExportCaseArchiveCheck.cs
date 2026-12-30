using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Queries.ExportCaseArchive;

/// <summary>
/// A case whose package the user may not have is refused before anything is ordered.
/// </summary>
/// <param name="archive">Knows who may take the package.</param>
internal sealed class ExportCaseArchiveCheck(CaseArchive archive) : IReportOrderCheck<ExportCaseArchiveQuery>
{
    /// <inheritdoc />
    public async Task<Error?> CheckAsync(ExportCaseArchiveQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var found = await archive.FindAllowedAsync(query.Id, cancellationToken);
        return found.IsSuccess ? null : found.Error;
    }
}
