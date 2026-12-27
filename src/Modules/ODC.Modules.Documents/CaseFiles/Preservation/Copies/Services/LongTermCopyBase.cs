using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// The file a new version is made of.
/// </summary>
/// <param name="Content">Its content.</param>
/// <param name="Sha256">Its SHA-256.</param>
/// <param name="Version">The version of the copy it is, or <see langword="null"/> for the original.</param>
/// <param name="Reading">What the builder read from it.</param>
internal sealed record LongTermCopyBase(byte[] Content, string Sha256, LongTermCopyVersion? Version, LongTermCopyReading Reading);
