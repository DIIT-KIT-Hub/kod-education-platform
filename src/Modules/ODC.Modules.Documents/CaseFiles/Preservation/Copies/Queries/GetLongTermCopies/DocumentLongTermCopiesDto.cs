namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.GetLongTermCopies;

/// <summary>
/// The long-term copies of a document.
/// </summary>
/// <param name="Absence">Why there is none, or <see langword="null"/> when there is one, or an attempt failed, or the user may not
/// be told (a guest, a case the user does not see).</param>
/// <param name="Copies">The copies and the failed attempts; a guest sees the copies alone.</param>
public sealed record DocumentLongTermCopiesDto(LongTermCopyAbsence? Absence, IReadOnlyList<LongTermCopyDto> Copies);
