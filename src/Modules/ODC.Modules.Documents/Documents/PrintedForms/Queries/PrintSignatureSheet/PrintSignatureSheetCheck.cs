using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintSignatureSheet;

/// <summary>
/// A document the user does not see is not found before anything is ordered.
/// </summary>
/// <param name="access">Which documents the user may read about.</param>
internal sealed class PrintSignatureSheetCheck(DocumentAccess access) : IReportOrderCheck<PrintSignatureSheetQuery>
{
    /// <inheritdoc />
    public async Task<Error?> CheckAsync(PrintSignatureSheetQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await access.FindAsync(query.DocumentId, cancellationToken) is null ? DocumentService.NotFound() : null;
    }
}
