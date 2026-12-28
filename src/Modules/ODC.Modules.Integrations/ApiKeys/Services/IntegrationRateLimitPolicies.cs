using ODC.Modules.Integrations.Mcp.Services;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// The names of the rate limits of the module's endpoints.
/// </summary>
internal static class IntegrationRateLimitPolicies
{
    /// <summary>
    /// The changes of the keys and the webhooks, per person.
    /// </summary>
    public const string Changes = "integration-changes";

    /// <summary>
    /// The messages of the MCP address, per API key: a request takes one, a batch the rest of its own (<see cref="McpLimits"/>).
    /// </summary>
    public const string Mcp = "mcp";
}
