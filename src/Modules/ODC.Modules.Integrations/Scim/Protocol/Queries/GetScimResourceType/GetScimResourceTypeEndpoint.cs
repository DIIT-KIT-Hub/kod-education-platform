using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Queries.GetScimResourceType;

/// <summary>
/// <c>GET /api/v1/scim/v2/ResourceTypes/{name}</c>.
/// </summary>
internal sealed class GetScimResourceTypeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("ResourceTypes/{name}", Handle);

    /// <summary>
    /// Describes a kind of resource.
    /// </summary>
    /// <param name="name">The kind.</param>
    /// <param name="context">The request.</param>
    /// <param name="address">The base address.</param>
    /// <returns>The description.</returns>
    private static IResult Handle(string name, HttpContext context, ScimAddress address)
        => string.Equals(name, "User", StringComparison.OrdinalIgnoreCase)
            ? ScimAnswers.Json(ScimDiscovery.UserType(address.Build()))
            : ScimAnswers.Refuse(context, Error.NotFound());
}
