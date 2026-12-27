using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;

/// <summary>
/// The long-term copy of a signature file of a closed case: the original with validation data and archive time-stamps added.
/// The original is never touched. A row without a file tells of attempts that failed. The audit entries of the steps say what
/// happened, so the record of changes leaves the row out.
/// </summary>
[AuditIgnore]
public sealed class LongTermCopy
{
    /// <summary>
    /// Maximum length of <see cref="Authority"/>.
    /// </summary>
    public const int AuthorityMaxLength = 300;

    /// <summary>
    /// The pause after the first failure; every further one doubles it.
    /// </summary>
    public static readonly TimeSpan FirstPause = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The longest pause.
    /// </summary>
    public static readonly TimeSpan LongestPause = TimeSpan.FromDays(1);

    /// <summary>
    /// The pause after a refusal that lies in the file or its case (<see cref="IsSettled"/>).
    /// </summary>
    public static readonly TimeSpan SettledPause = TimeSpan.FromDays(30);

    /// <summary>
    /// Initializes a new instance of the <see cref="LongTermCopy"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="signatureId">The signature whose file is extended.</param>
    /// <param name="sourceSha256">The SHA-256 of that file.</param>
    /// <param name="format">Its format.</param>
    /// <param name="form">How it is extended.</param>
    public LongTermCopy(Guid documentId, Guid signatureId, string sourceSha256, SignatureFormat format, LongTermCopyForm form)
    {
        Id = Guid.CreateVersion7();
        DocumentId = documentId;
        SignatureId = signatureId;
        SourceSha256 = sourceSha256;
        Format = format;
        Form = form;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="LongTermCopy"/> class for EF Core materialization.
    /// </summary>
    private LongTermCopy() => SourceSha256 = string.Empty;

    /// <summary>
    /// Gets the identifier.
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the signature whose file is extended.
    /// </summary>
    public Guid SignatureId { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of the original.
    /// </summary>
    public string SourceSha256 { get; private set; }

    /// <summary>
    /// Gets the format of the signature.
    /// </summary>
    public SignatureFormat Format { get; private set; }

    /// <summary>
    /// Gets how the copy is extended.
    /// </summary>
    public LongTermCopyForm Form { get; private set; }

    /// <summary>
    /// Gets the storage key of the copy, or <see langword="null"/> before the first time-stamp.
    /// </summary>
    public string? StorageKey { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of the copy.
    /// </summary>
    public string? Sha256 { get; private set; }

    /// <summary>
    /// Gets the size of the copy in bytes.
    /// </summary>
    public long? Size { get; private set; }

    /// <summary>
    /// Gets the storage key of the version before it, kept until the next renewal.
    /// </summary>
    public string? PreviousStorageKey { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of the version before it.
    /// </summary>
    public string? PreviousSha256 { get; private set; }

    /// <summary>
    /// Gets the size of the version before it in bytes.
    /// </summary>
    public long? PreviousSize { get; private set; }

    /// <summary>
    /// Gets how many archive time-stamps the copy holds, those the original had included.
    /// </summary>
    public int StampCount { get; private set; }

    /// <summary>
    /// Gets the time of the first stamp the cabinet put.
    /// </summary>
    public DateTimeOffset? FirstStampedAt { get; private set; }

    /// <summary>
    /// Gets the time of the newest stamp.
    /// </summary>
    public DateTimeOffset? LastStampedAt { get; private set; }

    /// <summary>
    /// Gets the authority of the newest stamp.
    /// </summary>
    public string? Authority { get; private set; }

    /// <summary>
    /// Gets the end of the certificate of that authority.
    /// </summary>
    public DateTimeOffset? AuthorityValidUntil { get; private set; }

    /// <summary>
    /// Gets when the copy is to be renewed.
    /// </summary>
    public DateTimeOffset? RenewAt { get; private set; }

    /// <summary>
    /// Gets what verifies the newest stamp, gathered right after it and put into the file at the next renewal (JSON).
    /// </summary>
    public byte[]? PendingValidationData { get; private set; }

    /// <summary>
    /// Gets why the last attempt failed, or <see langword="null"/> when it did not.
    /// </summary>
    public LongTermCopyFailure? Failure { get; private set; }

    /// <summary>
    /// Gets when the last attempt failed.
    /// </summary>
    public DateTimeOffset? FailedAt { get; private set; }

    /// <summary>
    /// Gets how many attempts failed in a row.
    /// </summary>
    public int FailedAttempts { get; private set; }

    /// <summary>
    /// Gets when the next attempt is made after a failure.
    /// </summary>
    public DateTimeOffset? NextAttemptAt { get; private set; }

    /// <summary>
    /// Gets when the stored copy was found damaged; a new version makes it whole again.
    /// </summary>
    public DateTimeOffset? DamagedAt { get; private set; }

    /// <summary>
    /// Gets the version there is, or <see langword="null"/>.
    /// </summary>
    public LongTermCopyVersion? Current => StorageKey is { } key && Sha256 is { } sha256 && Size is { } size ? new(key, sha256, size) : null;

    /// <summary>
    /// Gets the version before it, or <see langword="null"/>.
    /// </summary>
    public LongTermCopyVersion? Previous => PreviousStorageKey is { } key && PreviousSha256 is { } sha256 && PreviousSize is { } size ? new(key, sha256, size) : null;

    /// <summary>
    /// Whether a refusal lies in the file, its certificates or its case, so asking again soon changes nothing.
    /// </summary>
    /// <param name="failure">The refusal.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsSettled(LongTermCopyFailure failure) => failure is LongTermCopyFailure.CertificateRevoked
        or LongTermCopyFailure.DataMissing
        or LongTermCopyFailure.Lapsed
        or LongTermCopyFailure.Unreadable
        or LongTermCopyFailure.Encrypted
        or LongTermCopyFailure.TooLarge
        or LongTermCopyFailure.LimitReached
        or LongTermCopyFailure.NotNeeded;

    /// <summary>
    /// Takes over a new version; the failures before it are over.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <param name="madeOf">The version of the copy it was made of, kept beside it; <see langword="null"/> when it was made of the original.</param>
    /// <param name="stamping">Its time-stamp.</param>
    /// <returns>The keys of the files no longer needed.</returns>
    public IReadOnlyList<string> Take(LongTermCopyVersion version, LongTermCopyVersion? madeOf, LongTermStamping stamping)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(stamping);
        string?[] had = [StorageKey, PreviousStorageKey];
        StorageKey = version.StorageKey;
        Sha256 = version.Sha256;
        Size = version.Size;
        PreviousStorageKey = madeOf?.StorageKey;
        PreviousSha256 = madeOf?.Sha256;
        PreviousSize = madeOf?.Size;
        StampCount = stamping.StampCount;
        FirstStampedAt ??= stamping.At;
        LastStampedAt = stamping.At;
        Authority = Shorten(stamping.Authority, AuthorityMaxLength);
        AuthorityValidUntil = stamping.AuthorityValidUntil;
        RenewAt = stamping.RenewAt;
        PendingValidationData = stamping.PendingValidationData;
        DamagedAt = null;
        Failure = null;
        FailedAt = null;
        FailedAttempts = 0;
        NextAttemptAt = null;
        return [.. had.OfType<string>().Where(key => key != StorageKey && key != PreviousStorageKey)];
    }

    /// <summary>
    /// Records a failed attempt and when to try again.
    /// </summary>
    /// <param name="failure">Why it failed.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>Whether the attempt before did not fail for the same reason.</returns>
    public bool Fail(LongTermCopyFailure failure, DateTimeOffset moment)
    {
        var isNew = Failure != failure;
        Failure = failure;
        FailedAt = moment;
        var pause = FirstPause * Math.Pow(2, Math.Min(FailedAttempts, 16));
        pause = pause < LongestPause ? pause : LongestPause;
        NextAttemptAt = moment + (IsSettled(failure) ? SettledPause : pause);
        FailedAttempts++;
        return isNew;
    }

    /// <summary>
    /// Records that the stored copy is not the one that was kept.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    /// <returns>Whether it was not known before.</returns>
    public bool MarkDamaged(DateTimeOffset moment)
    {
        if (DamagedAt is not null)
        {
            return false;
        }

        DamagedAt = moment;
        return true;
    }

    /// <summary>
    /// Shortens a text to the length of its column.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <param name="length">The length.</param>
    /// <returns>What fits the column.</returns>
    internal static string Shorten(string value, int length)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Length > length ? value[..length] : value;
    }
}
