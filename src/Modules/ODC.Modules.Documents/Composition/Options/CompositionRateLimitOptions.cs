using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Composition.Options;

/// <summary>
/// The rate limit of making the files of documents, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class CompositionRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person has the file of a document made.
    /// </summary>
    [Range(1, 10_000)]
    public int DocumentCompositions { get; set; } = 120;
}
