using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Integrations.Scim.Protocol.Queries.ListScimSchemas;

/// <summary>
/// <c>GET /api/v1/scim/v2/Schemas</c>.
/// </summary>
internal sealed class ListScimSchemasEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("Schemas", Handle);

    /// <summary>
    /// Lists the schemas: that of a person with the attributes the cabinet keeps.
    /// </summary>
    /// <param name="address">The base address.</param>
    /// <returns>The list.</returns>
    private static IResult Handle(ScimAddress address) => ScimAnswers.Json(ScimResources.List([ScimDiscovery.UserSchema(address.Build())], 1, 1));
}
