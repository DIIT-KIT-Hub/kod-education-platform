using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;

/// <summary>
/// A time-stamp the cabinet put on a long-term copy: a row for every token, so the rows of a day are what the limit of the settings
/// counts. A CAdES file gets one for each signer at once: such rows have consecutive numbers and the same files before and after.
/// Rows are only added; they go with the copy.
/// </summary>
[AuditIgnore]
public sealed class LongTermCopyStamp
{
    /// <summary>
    /// Maximum length of <see cref="AuthoritySerial"/>.
    /// </summary>
    public const int AuthoritySerialMaxLength = 64;

    /// <summary>
    /// Initializes a new instance of the <see cref="LongTermCopyStamp"/> class.
    /// </summary>
    /// <param name="copyId">The copy.</param>
    /// <param name="number">Its number among the stamps of the copy, from 1.</param>
    /// <param name="stamping">The stamp.</param>
    /// <param name="sourceSha256">The SHA-256 of the file before it.</param>
    /// <param name="resultSha256">The SHA-256 of the file with it.</param>
    public LongTermCopyStamp(Guid copyId, int number, LongTermStamping stamping, string sourceSha256, string resultSha256)
    {
        ArgumentNullException.ThrowIfNull(stamping);
        CopyId = copyId;
        Number = number;
        StampedAt = stamping.At;
        Authority = LongTermCopy.Shorten(stamping.Authority, LongTermCopy.AuthorityMaxLength);
        AuthoritySerial = LongTermCopy.Shorten(stamping.AuthoritySerial, AuthoritySerialMaxLength);
        Digest = stamping.Digest;
        SourceSha256 = sourceSha256;
        ResultSha256 = resultSha256;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="LongTermCopyStamp"/> class for EF Core materialization.
    /// </summary>
    private LongTermCopyStamp()
    {
        Authority = string.Empty;
        AuthoritySerial = string.Empty;
        SourceSha256 = string.Empty;
        ResultSha256 = string.Empty;
    }

    /// <summary>
    /// Gets the copy.
    /// </summary>
    public Guid CopyId { get; private set; }

    /// <summary>
    /// Gets the number of the stamp.
    /// </summary>
    public int Number { get; private set; }

    /// <summary>
    /// Gets the time it certifies.
    /// </summary>
    public DateTimeOffset StampedAt { get; private set; }

    /// <summary>
    /// Gets the name of the authority.
    /// </summary>
    public string Authority { get; private set; }

    /// <summary>
    /// Gets the serial number of the authority's certificate.
    /// </summary>
    public string AuthoritySerial { get; private set; }

    /// <summary>
    /// Gets the digest it stamps.
    /// </summary>
    public EvidenceDigest Digest { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of the file before it.
    /// </summary>
    public string SourceSha256 { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of the file with it.
    /// </summary>
    public string ResultSha256 { get; private set; }
}
