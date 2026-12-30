using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Queries.ExportJournal;

/// <summary>
/// A book the user does not read is not found before anything is ordered.
/// </summary>
/// <param name="journals">Whose books the user reads.</param>
internal sealed class ExportJournalCheck(RegistrationJournalDesk journals) : IReportOrderCheck<ExportJournalQuery>
{
    /// <inheritdoc />
    public async Task<Error?> CheckAsync(ExportJournalQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await journals.GetReadableAsync(cancellationToken)).Exists(j => j.Id == query.JournalId) ? null : RegistrationJournalDesk.NotFound();
    }
}
