using ODC.Modules.Documents.CaseFiles.Dtos;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetDocumentCaseFile;

/// <summary>
/// The case of a document on its card.
/// </summary>
/// <param name="CaseFile">The case, or <see langword="null"/> for none or one the user does not see.</param>
/// <param name="FiledAt">When the document was filed into it.</param>
/// <param name="IsHeld">Whether a legal hold forbids to destroy the document.</param>
/// <param name="Holds">The holds with their reasons, for whoever keeps the case or decides on its destruction.</param>
/// <param name="CanFile">Whether the user may file the document or move it to another case now.</param>
/// <param name="CanHold">Whether the user may place and lift legal holds on it.</param>
public sealed record DocumentCaseFileDto(
    CaseFileRefDto? CaseFile,
    DateTimeOffset? FiledAt,
    bool IsHeld,
    IReadOnlyList<LegalHoldDto> Holds,
    bool CanFile,
    bool CanHold);
