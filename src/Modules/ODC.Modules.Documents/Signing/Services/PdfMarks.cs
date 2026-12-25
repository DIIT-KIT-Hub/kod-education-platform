namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The signatures of a finished PDF.
/// </summary>
/// <param name="Verdict">Whether the file can be taken: the last mark covers it to its end, or only validation data follow.</param>
/// <param name="Part">The part the verdict is about.</param>
/// <param name="Marks">The signatures and document time-stamps, in the order they were made.</param>
/// <param name="Revocation">The revocation answers the file's security store holds.</param>
internal sealed record PdfMarks(PdfCheck Verdict, PdfPart Part, IReadOnlyList<PdfMark> Marks, IReadOnlyList<byte[]> Revocation);
