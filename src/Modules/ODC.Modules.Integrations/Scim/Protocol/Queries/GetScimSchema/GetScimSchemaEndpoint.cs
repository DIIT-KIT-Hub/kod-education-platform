using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Protocol.Queries.GetScimSchema;

/// <summary>
/// <c>GET /api/v1/scim/v2/Schemas/{name}</c>.
/// </summary>
internal sealed class GetScimSchemaEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("Schemas/{name}", Handle);

    /// <summary>
    /// Describes a schema.
    /// </summary>
    /// <param name="name">The schema.</param>
    /// <param name="context">The request.</param>
    /// <param name="address">The base address.</param>
    /// <returns>The description.</returns>
    private static IResult Handle(string name, HttpContext context, ScimAddress address)
        => string.Equals(name, ScimNames.User, StringComparison.OrdinalIgnoreCase)
            ? ScimAnswers.Json(ScimDiscovery.UserSchema(address.Build()))
            : ScimAnswers.Refuse(context, Error.NotFound());
}
