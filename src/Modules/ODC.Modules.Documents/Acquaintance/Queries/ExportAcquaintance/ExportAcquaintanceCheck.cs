using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.ExportAcquaintance;

/// <summary>
/// A round the user does not keep is not found before anything is ordered.
/// </summary>
/// <param name="desk">Who keeps the rounds of a document.</param>
internal sealed class ExportAcquaintanceCheck(AcquaintanceDesk desk) : IReportOrderCheck<ExportAcquaintanceQuery>
{
    /// <inheritdoc />
    public async Task<Error?> CheckAsync(ExportAcquaintanceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var found = await desk.FindRoundAsync(query.DocumentId, query.RoundId, cancellationToken);
        return found.IsSuccess ? null : found.Error;
    }
}
