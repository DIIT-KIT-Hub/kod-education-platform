using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Options;

/// <summary>
/// The rate limits of the documents, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class DocumentRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person sends the same document for signing again: every time its signers are
    /// notified anew (audit OBJ-04).
    /// </summary>
    [Range(1, 10_000)]
    public int DocumentSubmissions { get; set; } = 5;

    /// <summary>
    /// Gets or sets how many times an hour one person sends documents for signing, all their documents together: a new
    /// document has a fresh <see cref="DocumentSubmissions"/> (review R4-C04).
    /// </summary>
    [Range(1, 100_000)]
    public int Submissions { get; set; } = 60;

    /// <summary>
    /// Gets or sets how many times a day one person sends documents for signing, all their documents together.
    /// </summary>
    [Range(1, 100_000)]
    public int SubmissionsPerDay { get; set; } = 300;

    /// <summary>
    /// Gets or sets how many times an hour one person asks the same signer to sign, whatever the documents (review R4-C04).
    /// </summary>
    [Range(1, 100_000)]
    public int SignatureRequests { get; set; } = 30;

    /// <summary>
    /// Gets or sets how many times a day one person asks the same signer to sign, whatever the documents.
    /// </summary>
    [Range(1, 100_000)]
    public int SignatureRequestsPerDay { get; set; } = 150;
}
