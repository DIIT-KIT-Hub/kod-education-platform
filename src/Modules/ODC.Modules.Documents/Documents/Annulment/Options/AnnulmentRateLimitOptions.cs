using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Annulment.Options;

/// <summary>
/// The rate limit of beginning annulments, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class AnnulmentRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person begins the annulment of a document (each time its parties are asked).
    /// </summary>
    [Range(1, 10_000)]
    public int DocumentAnnulments { get; set; } = 20;
}
