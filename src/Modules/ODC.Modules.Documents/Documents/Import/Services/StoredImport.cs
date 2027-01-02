using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Domain;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// What was stored for a document being imported.
/// </summary>
/// <param name="Container">The received file.</param>
/// <param name="Documents">Its documents: the first is the document's, the others its annexes'.</param>
/// <param name="Check">The check by the trusted lists of the EU.</param>
/// <param name="Reports">The reports of that check, if it was made.</param>
internal sealed record StoredImport(
    StoredFile Container,
    List<StoredFile> Documents,
    EuropeanCheckResult Check,
    IReadOnlyDictionary<EuropeanReportKind, StoredFile> Reports);
