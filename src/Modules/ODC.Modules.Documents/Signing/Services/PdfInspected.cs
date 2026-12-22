namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The outcome of the structural check of a signed PDF (<see cref="PdfInspection"/>).
/// </summary>
/// <param name="Verdict">The verdict.</param>
/// <param name="Part">The part of the file it is about.</param>
/// <param name="Stamps">The byte ranges of the document time-stamps after the signature (their tokens are for the
/// caller to verify).</param>
/// <param name="Revocation">The revocation data of the document security store, when the signature brought one: OCSP
/// answers and revocation lists.</param>
internal sealed record PdfInspected(PdfCheck Verdict, PdfPart Part, IReadOnlyList<PdfByteRange> Stamps, IReadOnlyList<byte[]> Revocation);
