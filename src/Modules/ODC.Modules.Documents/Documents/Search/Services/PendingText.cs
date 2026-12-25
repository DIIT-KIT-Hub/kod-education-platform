namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// A file whose text is to be read.
/// </summary>
internal sealed class PendingText
{
    /// <summary>Gets the document.</summary>
    public required Guid DocumentId { get; init; }

    /// <summary>Gets the digest of the file.</summary>
    public required string Sha256 { get; init; }

    /// <summary>Gets the key of the file in the storage.</summary>
    public required string StorageKey { get; init; }

    /// <summary>Gets the name of the file.</summary>
    public required string FileName { get; init; }

    /// <summary>Gets how many times the storage did not give the file.</summary>
    public int Attempts { get; init; }
}
