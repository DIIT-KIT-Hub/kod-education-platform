namespace ODC.Modules.Documents.Signing.Queries.ListSignedFiles;

/// <summary>
/// A signed file kept beside a detached signature.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="FileName">The file name.</param>
/// <param name="Size">The size in bytes.</param>
public sealed record SignedFileOriginalDto(Guid Id, string FileName, long Size);
