using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Templates.Options;

/// <summary>
/// The rate limit of the templates, in the section every rate limit shares (<c>RateLimits</c>).
/// </summary>
public sealed class DocumentTemplateRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person adds, changes or deletes templates.
    /// </summary>
    [Range(1, 10_000)]
    public int DocumentTemplates { get; set; } = 60;
}
