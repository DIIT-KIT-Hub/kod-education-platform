using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Documents.Documents.Views.Domain;

/// <summary>
/// When a person other than the author opened a document and its files (one row per person and document, written by
/// single statements of <see cref="Services.DocumentActivity"/>). It is no change of anybody's data: the record of changes
/// of the audit trail leaves it out (the downloads have entries of their own).
/// </summary>
/// <param name="documentId">The document.</param>
/// <param name="memberId">The person.</param>
[AuditIgnore]
public sealed class DocumentView(Guid documentId, Guid memberId)
{
    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; } = documentId;

    /// <summary>
    /// Gets the person (a member's identifier: nothing of the profile is copied).
    /// </summary>
    public Guid MemberId { get; private set; } = memberId;

    /// <summary>
    /// Gets the moment the card was opened first; <see langword="null"/> while only a file was.
    /// </summary>
    public DateTimeOffset? FirstViewedAt { get; init; }

    /// <summary>
    /// Gets the moment the card was opened last.
    /// </summary>
    public DateTimeOffset? LastViewedAt { get; init; }

    /// <summary>
    /// Gets how many times the card was opened.
    /// </summary>
    public int ViewCount { get; init; }

    /// <summary>
    /// Gets the moment a file of the document was opened or downloaded last.
    /// </summary>
    public DateTimeOffset? LastDownloadedAt { get; init; }

    /// <summary>
    /// Gets how many times a file of the document was opened or downloaded.
    /// </summary>
    public int DownloadCount { get; init; }
}
