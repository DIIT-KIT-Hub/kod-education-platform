using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Domain;

/// <summary>
/// The evidence record of a closed case: what proves that its files existed, unchanged, at the times of the stamps. A row
/// without a record tells of attempts that failed. The audit entries of the steps say what happened, so the record of
/// changes leaves the row out.
/// </summary>
[AuditIgnore]
public sealed class CaseEvidence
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
    /// Initializes a new instance of the <see cref="CaseEvidence"/> class.
    /// </summary>
    /// <param name="caseFileId">The case.</param>
    public CaseEvidence(Guid caseFileId) => CaseFileId = caseFileId;

    /// <summary>
    /// Initializes a new instance of the <see cref="CaseEvidence"/> class for EF Core materialization.
    /// </summary>
    private CaseEvidence()
    {
    }

    /// <summary>
    /// Gets the case.
    /// </summary>
    public Guid CaseFileId { get; private set; }

    /// <summary>
    /// Gets the evidence record (RFC 4998, DER), or <see langword="null"/> before the first stamp.
    /// </summary>
    public byte[]? Record { get; private set; }

    /// <summary>
    /// Gets the list of the case's files and signatures the record covers beside the files themselves (JSON).
    /// </summary>
    public byte[]? Inventory { get; private set; }

    /// <summary>
    /// Gets the digest of the newest chain.
    /// </summary>
    public EvidenceDigest? Digest { get; private set; }

    /// <summary>
    /// Gets how many files the record covers.
    /// </summary>
    public int FileCount { get; private set; }

    /// <summary>
    /// Gets the time of the first stamp.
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
    /// Gets how many times the record was renewed.
    /// </summary>
    public int RenewalCount { get; private set; }

    /// <summary>
    /// Gets when the record is to be renewed.
    /// </summary>
    public DateTimeOffset? RenewAt { get; private set; }

    /// <summary>
    /// Gets why the last attempt failed, or <see langword="null"/> when it did not.
    /// </summary>
    public EvidenceFailure? Failure { get; private set; }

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
    /// Keeps the first record.
    /// </summary>
    /// <param name="stamping">The record.</param>
    /// <param name="inventory">The list it covers.</param>
    /// <param name="fileCount">How many files it covers.</param>
    public void Begin(EvidenceStamping stamping, byte[] inventory, int fileCount)
    {
        ArgumentNullException.ThrowIfNull(stamping);
        if (Record is not null)
        {
            throw new InvalidOperationException("The case has an evidence record already: it is only renewed.");
        }

        Inventory = inventory;
        FileCount = fileCount;
        FirstStampedAt = stamping.At;
        Take(stamping);
    }

    /// <summary>
    /// Keeps a renewed record.
    /// </summary>
    /// <param name="stamping">The record.</param>
    public void Renew(EvidenceStamping stamping)
    {
        ArgumentNullException.ThrowIfNull(stamping);
        if (Record is null)
        {
            throw new InvalidOperationException("The case has no evidence record to renew.");
        }

        RenewalCount++;
        Take(stamping);
    }

    /// <summary>
    /// Records a failed attempt and when to try again.
    /// </summary>
    /// <param name="failure">Why it failed.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>Whether the attempt before did not fail for the same reason.</returns>
    public bool Fail(EvidenceFailure failure, DateTimeOffset moment)
    {
        var isNew = Failure != failure;
        Failure = failure;
        FailedAt = moment;
        var pause = FirstPause * Math.Pow(2, Math.Min(FailedAttempts, 16));
        NextAttemptAt = moment + (pause < LongestPause ? pause : LongestPause);
        FailedAttempts++;
        return isNew;
    }

    /// <summary>
    /// Takes over a stamped record; the failures before it are over.
    /// </summary>
    /// <param name="stamping">The record.</param>
    private void Take(EvidenceStamping stamping)
    {
        Record = stamping.Record;
        Digest = stamping.Digest;
        LastStampedAt = stamping.At;
        Authority = stamping.Authority.Length > AuthorityMaxLength ? stamping.Authority[..AuthorityMaxLength] : stamping.Authority;
        AuthorityValidUntil = stamping.AuthorityValidUntil;
        RenewAt = stamping.RenewAt;
        Failure = null;
        FailedAt = null;
        FailedAttempts = 0;
        NextAttemptAt = null;
    }
}
