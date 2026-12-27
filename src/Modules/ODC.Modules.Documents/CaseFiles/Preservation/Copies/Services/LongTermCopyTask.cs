using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;

/// <summary>
/// A signature whose copy is to be made or renewed.
/// </summary>
/// <param name="SignatureId">The signature.</param>
/// <param name="DocumentId">The document.</param>
/// <param name="CaseFileId">The case.</param>
/// <param name="File">The signature file.</param>
/// <param name="Format">Its format.</param>
/// <param name="Level">Its level.</param>
/// <param name="SignerValidTo">The end of the signer's certificate.</param>
/// <param name="Document">The signed file of the document.</param>
/// <param name="RetentionKind">How long the case is kept.</param>
/// <param name="RetainUntil">The last day the case is kept, or <see langword="null"/>.</param>
internal sealed record LongTermCopyTask(
    Guid SignatureId,
    Guid DocumentId,
    Guid CaseFileId,
    StoredFile File,
    SignatureFormat Format,
    string? Level,
    DateTimeOffset? SignerValidTo,
    StoredFile Document,
    CaseRetentionKind RetentionKind,
    DateOnly? RetainUntil)
{
    /// <summary>
    /// Gets the copy there is, or the record of failed attempts.
    /// </summary>
    public LongTermCopy? Copy { get; init; }

    /// <summary>
    /// Gets a value indicating whether a hold keeps the case whatever its period is.
    /// </summary>
    public bool IsHeld { get; init; }
}
