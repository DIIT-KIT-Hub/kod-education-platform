using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Options;

/// <summary>
/// The evidence records of the closed cases (section <c>Documents:LongTerm:TimeStamps</c>).
/// </summary>
public sealed class PreservationOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:LongTerm:TimeStamps";

    /// <summary>
    /// Gets or sets a value indicating whether the closed cases are stamped and their records renewed.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the address of the RFC 3161 service of a qualified provider. Its host is one the signing may contact:
    /// of the trust list, of the known servers or of <c>Signing:AllowedHosts</c>, on an allowed port. Plain <c>http</c> is
    /// accepted outside Development too, as most providers offer nothing else: the answer is signed, and the cabinet verifies
    /// the signature, the imprint, the nonce and the authority before it keeps anything; the request holds only a digest.
    /// </summary>
    [MaxLength(500)]
    public string? AuthorityUrl { get; set; }

    /// <summary>
    /// Gets or sets the digest of the records: SHA-256, SHA-384 or SHA-512. A stronger one than a record has makes the next
    /// round build a new hash tree for it; a weaker one changes no record there is.
    /// </summary>
    [Required]
    [AllowedValues("SHA-256", "SHA-384", "SHA-512")]
    public string DigestAlgorithm { get; set; } = "SHA-256";

    /// <summary>
    /// Gets or sets how many days before the end of the authority's certificate a record is renewed. Like
    /// <see cref="RenewAfterDays"/>, a change applies from the next stamp of each record.
    /// </summary>
    [Range(1, 3_650)]
    public int RenewBeforeDays { get; set; } = 90;

    /// <summary>
    /// Gets or sets after how many days a record is renewed at the latest.
    /// </summary>
    [Range(30, 3_650)]
    public int RenewAfterDays { get; set; } = 730;

    /// <summary>
    /// Gets or sets how many days a renewal may be late before the readiness is degraded.
    /// </summary>
    [Range(0, 365)]
    public int OverdueAfterDays { get; set; } = 7;

    /// <summary>
    /// Gets or sets how often the server looks for cases to stamp.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00")]
    public TimeSpan Period { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets or sets how many cases of one organization are stamped in a round, each with one request to the authority.
    /// </summary>
    [Range(1, 500)]
    public int BatchSize { get; set; } = 20;

    /// <summary>
    /// Gets or sets how many seconds one exchange with the authority may take.
    /// </summary>
    [Range(5, 120)]
    public int TimeoutSeconds { get; set; } = 30;
}
