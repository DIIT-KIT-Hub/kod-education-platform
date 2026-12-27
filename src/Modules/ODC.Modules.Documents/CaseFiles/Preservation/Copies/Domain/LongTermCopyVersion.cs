namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;

/// <summary>
/// A stored version of a long-term copy.
/// </summary>
/// <param name="StorageKey">The key of the file in the private storage.</param>
/// <param name="Sha256">The SHA-256 of its content, lowercase hexadecimal.</param>
/// <param name="Size">Its size in bytes.</param>
public sealed record LongTermCopyVersion(string StorageKey, string Sha256, long Size);
