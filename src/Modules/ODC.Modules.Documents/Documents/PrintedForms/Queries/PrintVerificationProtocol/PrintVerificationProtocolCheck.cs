using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintVerificationProtocol;

/// <summary>
/// A document the user does not see is not found before anything is ordered.
/// </summary>
/// <param name="access">Which documents the user may read about.</param>
internal sealed class PrintVerificationProtocolCheck(DocumentAccess access) : IReportOrderCheck<PrintVerificationProtocolQuery>
{
    /// <inheritdoc />
    public async Task<Error?> CheckAsync(PrintVerificationProtocolQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await access.FindAsync(query.DocumentId, cancellationToken) is null ? DocumentService.NotFound() : null;
    }
}
