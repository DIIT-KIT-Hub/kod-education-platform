using System.Text.RegularExpressions;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The object storage of the private files (section <c>Storage:S3</c>), used while <c>Storage:Provider</c> is
/// <see cref="StorageProvider.S3"/> and by the operator's <c>storage copy</c>. Every object is encrypted by the cabinet
/// before it leaves the server, so the storage holds neither a key nor a readable byte.
/// </summary>
public sealed partial class S3Options
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Storage:S3";

    /// <summary>
    /// Gets or sets the address of the storage (https; plain http only for this very machine in Development).
    /// </summary>
    public string ServiceUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the region the requests are signed for (MinIO and Ceph accept <c>us-east-1</c> unless told otherwise).
    /// </summary>
    public string Region { get; set; } = "us-east-1";

    /// <summary>
    /// Gets or sets the bucket. It must exist: the cabinet creates none.
    /// </summary>
    public string Bucket { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the identifier of the access key (a secret of the installation, never logged).
    /// </summary>
    public string AccessKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the secret of the access key (never logged).
    /// </summary>
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the bucket is named in the path instead of the host (MinIO, most Ceph installations).
    /// </summary>
    public bool ForcePathStyle { get; set; }

    /// <summary>
    /// Gets or sets what every object's name begins with, for a bucket shared with something else (empty: nothing).
    /// </summary>
    public string Prefix { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the size in megabytes from which a file is uploaded in parts.
    /// </summary>
    public int MultipartThresholdMegabytes { get; set; } = 64;

    /// <summary>
    /// Gets or sets how long one request to the storage may take, its body included, in seconds.
    /// </summary>
    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>
    /// Checks the settings.
    /// </summary>
    /// <param name="development">Whether this is a developer's machine, where plain http to it is allowed.</param>
    /// <returns>What is wrong with them (empty: nothing); no secret is named by its value.</returns>
    public IReadOnlyList<string> FindProblems(bool development)
    {
        List<string> problems = [];
        if (!Uri.TryCreate(ServiceUrl, UriKind.Absolute, out var address)
            || address.UserInfo.Length > 0
            || address.PathAndQuery != "/"
            || address.Fragment.Length > 0)
        {
            problems.Add("Storage:S3:ServiceUrl must be the address of the object storage alone, for example https://s3.example.com.");
        }
        else if (address.Scheme != Uri.UriSchemeHttps && !(development && address.Scheme == Uri.UriSchemeHttp && address.IsLoopback))
        {
            problems.Add("Storage:S3:ServiceUrl must be https (plain http only to this very machine, in Development).");
        }

        if (!BucketPattern().IsMatch(Bucket))
        {
            problems.Add("Storage:S3:Bucket must name the bucket (3 to 63 lower-case letters, digits, dots and dashes).");
        }

        if (string.IsNullOrWhiteSpace(Region))
        {
            problems.Add("Storage:S3:Region must name the region the requests are signed for.");
        }

        if (string.IsNullOrWhiteSpace(AccessKey) || string.IsNullOrWhiteSpace(SecretKey))
        {
            problems.Add("Storage:S3:AccessKey and Storage:S3:SecretKey are required.");
        }

        if (Prefix.Length > 0 && !PrefixPattern().IsMatch(Prefix))
        {
            problems.Add("Storage:S3:Prefix may hold names of letters, digits, dashes and underscores separated by single slashes.");
        }

        if (MultipartThresholdMegabytes is < 5 or > 4096)
        {
            problems.Add("Storage:S3:MultipartThresholdMegabytes must be between 5 and 4096.");
        }

        if (TimeoutSeconds is < 5 or > 3600)
        {
            problems.Add("Storage:S3:TimeoutSeconds must be between 5 and 3600.");
        }

        return problems;
    }

    /// <summary>
    /// Matches names of buckets.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("^[a-z0-9][a-z0-9.-]{1,61}[a-z0-9]$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BucketPattern();

    /// <summary>
    /// Matches prefixes of object names.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("^[A-Za-z0-9_-]+(?:/[A-Za-z0-9_-]+)*/?$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PrefixPattern();
}
