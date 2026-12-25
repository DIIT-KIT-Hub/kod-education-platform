using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Integrations.Scim.Protocol.Queries.DescribeScimProvider;

/// <summary>
/// <c>GET /api/v1/scim/v2/ServiceProviderConfig</c>.
/// </summary>
internal sealed class DescribeScimProviderEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("ServiceProviderConfig", Handle);

    /// <summary>
    /// Tells what of SCIM 2.0 the cabinet supports.
    /// </summary>
    /// <param name="address">The base address.</param>
    /// <returns>The configuration.</returns>
    private static IResult Handle(ScimAddress address) => ScimAnswers.Json(ScimDiscovery.ProviderConfig(address.Build()));
}
