using ODC.Modules.Integrations.ApiKeys.Commands.CreateApiKey;
using ODC.Modules.Integrations.ApiKeys.Commands.RevokeApiKey;
using ODC.Modules.Integrations.ApiKeys.Commands.RevokeMemberApiKey;
using ODC.Modules.Integrations.ApiKeys.Queries.GetApiKeyOptions;
using ODC.Modules.Integrations.ApiKeys.Queries.ListAllApiKeys;
using ODC.Modules.Integrations.ApiKeys.Queries.ListApiKeys;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Integrations.ApiKeys.Endpoints;

/// <summary>
/// The personal API keys: one's own, and for an administrator of people those of the organization.
/// </summary>
internal static class ApiKeysEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/integrations/api-keys</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapApiKeys(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/integrations/api-keys")
            .WithTags("ApiKeys")
            .MapEndpoint<ListApiKeysEndpoint>()
            .MapEndpoint<GetApiKeyOptionsEndpoint>()
            .MapEndpoint<CreateApiKeyEndpoint>()
            .MapEndpoint<RevokeApiKeyEndpoint>()
            .MapEndpoint<ListAllApiKeysEndpoint>()
            .MapEndpoint<RevokeMemberApiKeyEndpoint>();
}
