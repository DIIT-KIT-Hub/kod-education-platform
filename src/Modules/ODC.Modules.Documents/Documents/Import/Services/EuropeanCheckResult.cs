using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Platform.Infrastructure.Validation;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// A check by the trusted lists of the EU before it is kept.
/// </summary>
/// <param name="Check">What was concluded.</param>
/// <param name="Validation">The answer with the reports; <see langword="null"/> when the check was not made.</param>
internal sealed record EuropeanCheckResult(EuropeanCheck Check, EuropeanValidation? Validation)
{
    /// <summary>
    /// Gets how many bytes the reports take in the storage.
    /// </summary>
    public long Size => Validation is null ? 0 : (long)Validation.EtsiReport.Length + Validation.PdfReport.Length;

    /// <summary>
    /// Records the check in an import whose signatures were recorded already.
    /// </summary>
    /// <param name="import">The import.</param>
    /// <param name="reports">The stored reports.</param>
    /// <param name="now">The moment of the check.</param>
    /// <returns>The storage keys of the reports that are no longer named.</returns>
    public IReadOnlyList<string> ApplyTo(DocumentImport import, IReadOnlyDictionary<EuropeanReportKind, StoredFile> reports, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(import);
        ArgumentNullException.ThrowIfNull(reports);
        var listsAt = Validation?.ListsAt ?? now;
        return import.RecordEuropean(Check, [.. reports.Select(r => new EuropeanReport(import.Id, r.Key, r.Value, now, listsAt))]);
    }
}
