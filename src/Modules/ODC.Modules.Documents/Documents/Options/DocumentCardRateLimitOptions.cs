using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Options;

/// <summary>
/// The rate limits of the document card (comments and views), in the section every rate limit shares
/// (<c>RateLimits</c>).
/// </summary>
public sealed class DocumentCardRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times a minute one person writes, edits or deletes comments to documents.
    /// </summary>
    [Range(1, 10_000)]
    public int DocumentComments { get; set; } = 10;

    /// <summary>
    /// Gets or sets how many times an hour one person writes, edits or deletes comments to documents.
    /// </summary>
    [Range(1, 100_000)]
    public int DocumentCommentsPerHour { get; set; } = 100;

    /// <summary>
    /// Gets or sets how many times a minute the pages of one person record that a document was opened.
    /// </summary>
    [Range(1, 10_000)]
    public int DocumentViews { get; set; } = 60;
}
