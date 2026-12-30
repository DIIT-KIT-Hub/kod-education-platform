namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// A job as its owner sees it: an export being prepared or an import of a file.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Direction">Whether a file is made or read.</param>
/// <param name="Kind">What it is about (for example <c>documents.register</c>); the client names it.</param>
/// <param name="State">The state.</param>
/// <param name="Format">The format of an exported file.</param>
/// <param name="FileName">The name of the file made, or of the file given; <see langword="null"/> while there is none.</param>
/// <param name="FileSize">Its size in bytes.</param>
/// <param name="CanDownload">Whether the file can be downloaded now.</param>
/// <param name="CanCancel">Whether the job can still be given up.</param>
/// <param name="CanConfirm">Whether the import can be confirmed: it was checked and nothing is wrong.</param>
/// <param name="Report">What the import did or would do.</param>
/// <param name="Error">Why it failed, in the language of the reader.</param>
/// <param name="CreatedAt">When it was asked for.</param>
/// <param name="FinishedAt">When it ended.</param>
/// <param name="ExpiresAt">When its files are deleted.</param>
/// <param name="IsNew">Whether it ended and its owner has not seen that yet.</param>
public sealed record JobDto(
    Guid Id,
    JobDirection Direction,
    string Kind,
    JobState State,
    string? Format,
    string? FileName,
    long? FileSize,
    bool CanDownload,
    bool CanCancel,
    bool CanConfirm,
    ImportOutcome? Report,
    string? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt,
    DateTimeOffset? ExpiresAt,
    bool IsNew);
