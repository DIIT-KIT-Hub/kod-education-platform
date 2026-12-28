using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Integrations.ApiKeys.Options;

/// <summary>
/// The rate limits of the integrations' own pages and of the MCP address (section <c>RateLimits</c>).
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
    /// Gets or sets how many messages a minute one API key sends to the MCP address; a batch counts by its messages.
    /// </summary>
    [Range(1, 10_000)]
    public int Mcp { get; set; } = 120;
}
