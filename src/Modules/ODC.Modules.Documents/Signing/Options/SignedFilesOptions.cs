using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Signing.Options;

/// <summary>
/// Where the files signed with the file signing tool are kept and how much may be kept (<c>Signing:SignedFiles</c>).
/// </summary>
public sealed class SignedFilesOptions
{
    /// <summary>
    /// The highest limit of the signed files of one upload that may be configured, in megabytes (the endpoint takes no
    /// larger request).
    /// </summary>
    public const int MaxFilesLimitMegabytes = 200;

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
    /// so the server can check it; only a detached signature keeps them).
    /// </summary>
    [Range(1, MaxFilesLimitMegabytes)]
    public int MaxFilesMegabytes { get; set; } = 60;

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
}
