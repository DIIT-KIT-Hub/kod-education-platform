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
    /// The requests of the MCP address, per API key.
    /// </summary>
    public const string Mcp = "mcp";
}
