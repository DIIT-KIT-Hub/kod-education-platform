using ODC.Modules.Documents.Documents.Search.Domain;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// A scan whose words are to be recognized.
/// </summary>
internal sealed record PendingScan
{
    /// <summary>Gets the document.</summary>
    public required Guid DocumentId { get; init; }

    /// <summary>Gets the digest of the file.</summary>
    public required string Sha256 { get; init; }

    /// <summary>Gets the key of the file in the storage.</summary>
    public required string StorageKey { get; init; }

    /// <summary>Gets the size of the file.</summary>
    public required long Size { get; init; }

    /// <summary>Gets the moment that stands in the row (<see cref="DocumentText.RecognizeAt"/>): whoever changes it has the scan.</summary>
    public required DateTimeOffset? RecognizeAt { get; init; }

    /// <summary>Gets how many times the recognition gave no answer about it.</summary>
    public required int Attempts { get; init; }

    /// <summary>Gets the moment it was given to the recognition before.</summary>
    public required DateTimeOffset? RecognizedAt { get; init; }

    /// <summary>Gets how many pages of the scan the parts read before have dealt with (<see cref="DocumentText.RecognizedPages"/>).</summary>
    public required int Pages { get; init; }
}
