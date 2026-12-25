using ODC.Modules.Integrations.Scim.Connections.Commands.CreateScimConnection;
using ODC.Modules.Integrations.Scim.Connections.Commands.RenewScimToken;
using ODC.Modules.Integrations.Scim.Connections.Commands.RevokeScimConnection;
using ODC.Modules.Integrations.Scim.Connections.Queries.GetScimOptions;
using ODC.Modules.Integrations.Scim.Connections.Queries.ListScimConnections;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Integrations.Scim.Connections.Endpoints;

/// <summary>
/// The provisioning connections an administrator of people keeps.
/// </summary>
internal static class ScimConnectionsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/integrations/scim-connections</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The endpoints.</param>
    public static void MapScimConnections(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/integrations/scim-connections")
            .WithTags("ScimConnections")
            .MapEndpoint<ListScimConnectionsEndpoint>()
            .MapEndpoint<GetScimOptionsEndpoint>()
            .MapEndpoint<CreateScimConnectionEndpoint>()
            .MapEndpoint<RenewScimTokenEndpoint>()
            .MapEndpoint<RevokeScimConnectionEndpoint>();
}
