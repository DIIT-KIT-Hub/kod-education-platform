using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Documents.Documents.Search.Domain;

/// <summary>
/// The text of one file of a document, kept to be searched: a row per document and content (its SHA-256), so the text of the
/// file as it is and of the one last sent stand beside each other while the author corrects the document, and a search
/// compares the digest with that of the version it may show: a row left from a replaced file never answers. Rows are written
/// by single statements (<see cref="Services.DocumentIndexer"/>). The record of changes of the audit trail leaves them out:
/// they hold what the documents say.
/// </summary>
/// <param name="documentId">The document.</param>
/// <param name="fileSha256">The digest of the file.</param>
[AuditIgnore]
public sealed class DocumentText(Guid documentId, string fileSha256)
{
    /// <summary>
    /// The version of the extraction: a greater one reads every file again.
    /// </summary>
    public const int CurrentVersion = 2;

    /// <summary>
    /// The version of a row whose file is to be read again; its text is searched until then.
    /// </summary>
    public const int StaleVersion = 0;

    /// <summary>
    /// The maximum length of <see cref="FailureCode"/>.
    /// </summary>
    public const int FailureCodeMaxLength = 32;

    /// <summary>
    /// The most bytes of text (UTF-8) kept of one file.
    /// </summary>
    public const int MaxTextBytes = 1024 * 1024;

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; } = documentId;

    /// <summary>
    /// Gets the lowercase hexadecimal SHA-256 digest of the file the text was read from.
    /// </summary>
    public string FileSha256 { get; private set; } = fileSha256;

    /// <summary>
    /// Gets what became of the file.
    /// </summary>
    public DocumentTextState State { get; init; }

    /// <summary>
    /// Gets why the text could not be read, or the words of a scan recognized (a short code), else <see langword="null"/>.
    /// </summary>
    public string? FailureCode { get; init; }

    /// <summary>
    /// Gets the text, or <see langword="null"/> without one.
    /// </summary>
    public string? Text { get; init; }

    /// <summary>
    /// Gets where the text comes from.
    /// </summary>
    public DocumentTextSource Source { get; init; }

    /// <summary>
    /// Gets a value indicating whether the file holds more text than is kept.
    /// </summary>
    public bool IsTruncated { get; init; }

    /// <summary>
    /// Gets the moment the file was read.
    /// </summary>
    public DateTimeOffset ExtractedAt { get; init; }

    /// <summary>
    /// Gets the version of the extraction that read the file (<see cref="CurrentVersion"/>, or <see cref="StaleVersion"/>).
    /// </summary>
    public int ExtractorVersion { get; init; }

    /// <summary>
    /// Gets how many times in a row the storage did not give the file.
    /// </summary>
    public int Attempts { get; init; }

    /// <summary>
    /// Gets the moment the file is tried again, or <see langword="null"/> when nothing is left to try.
    /// </summary>
    public DateTimeOffset? NextAttemptAt { get; init; }

    /// <summary>
    /// Gets the moment from which the words of the file may be recognized, or <see langword="null"/> when it is no scan or
    /// was dealt with. It is set whether or not the recognition is on, so turning it on finds the scans of before; while one
    /// is being read, it is the moment another process may take it over.
    /// </summary>
    public DateTimeOffset? RecognizeAt { get; init; }

    /// <summary>
    /// Gets how many times in a row the recognition gave no answer about the file.
    /// </summary>
    public int RecognitionAttempts { get; init; }

    /// <summary>
    /// Gets the moment the file was last given to the recognition: the files of a day are counted by it.
    /// </summary>
    public DateTimeOffset? RecognizedAt { get; init; }

    /// <summary>
    /// Gets how many pages of a scan read in parts are dealt with: the next part begins after them. Zero for a scan not
    /// begun, and for one read in a single part.
    /// </summary>
    public int RecognizedPages { get; init; }
}
