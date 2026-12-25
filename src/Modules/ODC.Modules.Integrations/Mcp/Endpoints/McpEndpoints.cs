using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Modules.Integrations.Mcp.Queries.AnswerMcpMessage;
using ODC.Modules.Integrations.Mcp.Queries.RefuseMcpStream;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;

namespace ODC.Modules.Integrations.Mcp.Endpoints;

/// <summary>
/// The Model Context Protocol: an AI assistant reads documents with its person's API key.
/// </summary>
internal static class McpEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/mcp</c>. Only a key with the scope <see cref="ApiKeyScopes.Mcp"/> gets in; a browser's cookies do not
    /// count here.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapMcp(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/mcp")
            .WithTags("Mcp")
            .WithMetadata(new ApiKeyOnlyAttribute(ApiKeyScopes.Mcp))
            .RequireRateLimiting(IntegrationRateLimitPolicies.Mcp)
            .MapEndpoint<AnswerMcpMessageEndpoint>()
            .MapEndpoint<RefuseMcpStreamEndpoint>();
}
