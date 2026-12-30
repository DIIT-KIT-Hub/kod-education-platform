using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Integrations.ApiKeys.Options;

/// <summary>
/// The rate limits of the integrations' own pages, of the exports and imports made in the background and of the MCP address (section <c>RateLimits</c>).
/// </summary>
public sealed class IntegrationRateLimitOptions
{
    /// <summary>
    /// Gets or sets how many times an hour one person creates an API key, changes a webhook, tests it or sends a delivery
    /// again.
    /// </summary>
    [Range(1, 10_000)]
    public int IntegrationChanges { get; set; } = 60;

    /// <summary>
    /// Gets or sets how many times a minute one person gives a file to be imported, confirms or gives up a job or downloads a
    /// prepared file.
    /// </summary>
    [Range(1, 10_000)]
    public int Exchange { get; set; } = 30;

    /// <summary>
    /// Gets or sets how many messages a minute one API key sends to the MCP address; a batch counts by its messages.
    /// </summary>
    [Range(1, 10_000)]
    public int Mcp { get; set; } = 120;
}
