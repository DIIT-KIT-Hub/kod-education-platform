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
}
