using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Signing.Options;

/// <summary>
/// Where the files signed with the file signing tool are kept and how much may be kept (<c>Signing:SignedFiles</c>).
/// Every size limit of a save derives from <see cref="MaxFilesMegabytes"/>: the signature (<see cref="MaxSignature"/>),
/// the whole request the endpoint and Kestrel take (<see cref="MaxRequest"/>) and what the browser checks before it
/// sends anything (<c>GET /api/v1/signing/files/limits</c>); a reverse proxy in front must take
/// <see cref="MaxRequest"/> too (<c>client_max_body_size</c>, docs/DEPLOYMENT.md).
/// </summary>
public sealed class SignedFilesOptions
{
    /// <summary>
    /// The highest limit of the signed files of one upload that may be configured, in megabytes.
    /// </summary>
    public const int MaxFilesLimitMegabytes = 200;

    /// <summary>
    /// What a signature may hold besides the signed files, in megabytes: the certificates, the time stamps and the
    /// revocation data of a B-LT or B-LTA signature and the structure of its container.
    /// </summary>
    public const int SignatureOverheadMegabytes = 4;

    /// <summary>
    /// What a request may hold besides the signature and the files, in megabytes: the multipart boundaries, headers
    /// and form fields.
    /// </summary>
    public const int FormOverheadMegabytes = 1;

    /// <summary>
    /// The bytes in a megabyte.
    /// </summary>
    private const long Megabyte = 1024L * 1024;

    /// <summary>
    /// Gets or sets how many megabytes one person may keep in an organization.
    /// </summary>
    [Range(1, 1_048_576)]
    public int PersonQuotaMegabytes { get; set; } = 500;

    /// <summary>
    /// Gets or sets how many megabytes all the people of an organization may keep together.
    /// </summary>
    [Range(1, 104_857_600)]
    public int OrganizationQuotaMegabytes { get; set; } = 20_480;

    /// <summary>
    /// Gets or sets how many megabytes the signed files of one upload may take together (they come with the signature
    /// so the server can check it; only a detached signature keeps them). Every other limit of a save derives from it.
    /// </summary>
    [Range(1, MaxFilesLimitMegabytes)]
    public int MaxFilesMegabytes { get; set; } = 60;

    /// <summary>
    /// Gets or sets how many saves one person may have under way at once (more answer 429): a page cannot occupy the
    /// server with parallel uploads.
    /// </summary>
    [Range(1, 16)]
    public int ConcurrentSavesPerPerson { get; set; } = 2;

    /// <summary>
    /// Gets or sets how many saves of the whole server may hold their files in memory and verify them at once; the
    /// others wait their turn (at most <see cref="CheckWaitSeconds"/>, then 503 <c>signing_busy</c>). It bounds the
    /// memory the tool takes, whatever the number of its users.
    /// </summary>
    [Range(1, 64)]
    public int ConcurrentChecks { get; set; } = 2;

    /// <summary>
    /// Gets or sets how long a save waits for its turn to be verified, in seconds.
    /// </summary>
    [Range(1, 300)]
    public int CheckWaitSeconds { get; set; } = 30;

    /// <summary>
    /// Gets or sets how many days the files of a person who left the organization (their last position there went) are
    /// kept before they are deleted and their space freed; a person who gets a position again keeps them.
    /// </summary>
    [Range(0, 3650)]
    public int RetentionDaysAfterDeparture { get; set; } = 30;

    /// <summary>
    /// Gets the quota of one person in bytes.
    /// </summary>
    /// <returns>The bytes.</returns>
    public long PersonQuota() => PersonQuotaMegabytes * Megabyte;

    /// <summary>
    /// Gets the quota of an organization in bytes.
    /// </summary>
    /// <returns>The bytes.</returns>
    public long OrganizationQuota() => OrganizationQuotaMegabytes * Megabyte;

    /// <summary>
    /// Gets the limit of the signed files of one upload in bytes.
    /// </summary>
    /// <returns>The bytes.</returns>
    public long MaxFiles() => MaxFilesMegabytes * Megabyte;

    /// <summary>
    /// Gets the limit of the signature file in bytes: an enveloped signature holds the files and what
    /// <see cref="SignatureOverheadMegabytes"/> allows for.
    /// </summary>
    /// <returns>The bytes.</returns>
    public long MaxSignature() => (MaxFilesMegabytes + SignatureOverheadMegabytes) * Megabyte;

    /// <summary>
    /// Gets the limit of the whole request in bytes: the signature, the files and the form.
    /// </summary>
    /// <returns>The bytes.</returns>
    public long MaxRequest() => MaxFiles() + MaxSignature() + (FormOverheadMegabytes * Megabyte);

    /// <summary>
    /// Gets how long the files of a person who left are kept.
    /// </summary>
    /// <returns>The time.</returns>
    public TimeSpan RetentionAfterDeparture() => TimeSpan.FromDays(RetentionDaysAfterDeparture);
}
