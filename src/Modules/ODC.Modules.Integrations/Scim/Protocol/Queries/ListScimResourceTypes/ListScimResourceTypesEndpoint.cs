using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Integrations.Scim.Protocol.Queries.ListScimResourceTypes;

/// <summary>
/// <c>GET /api/v1/scim/v2/ResourceTypes</c>.
/// </summary>
internal sealed class ListScimResourceTypesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("ResourceTypes", Handle);

    /// <summary>
    /// Lists the kinds of resources: people alone.
    /// </summary>
    /// <param name="address">The base address.</param>
    /// <returns>The list.</returns>
    private static IResult Handle(ScimAddress address) => ScimAnswers.Json(ScimResources.List([ScimDiscovery.UserType(address.Build())], 1, 1));
}
