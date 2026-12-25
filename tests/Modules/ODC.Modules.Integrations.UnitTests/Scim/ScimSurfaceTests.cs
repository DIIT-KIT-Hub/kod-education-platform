using Microsoft.AspNetCore.Routing;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Security;

namespace ODC.Modules.Integrations.UnitTests.Scim;

/// <summary>
/// The addresses the token of a connection opens, held against the endpoints of the real host.
/// </summary>
public sealed class ScimSurfaceTests : IAsyncDisposable
{
    /// <summary>
    /// The addresses of the protocol, all there are.
    /// </summary>
    private static readonly string[] Addresses =
    [
        "DELETE /api/v1/scim/v2/Users/{id}",
        "GET /api/v1/scim/v2/ResourceTypes",
        "GET /api/v1/scim/v2/ResourceTypes/{name}",
        "GET /api/v1/scim/v2/Schemas",
        "GET /api/v1/scim/v2/Schemas/{name}",
        "GET /api/v1/scim/v2/ServiceProviderConfig",
        "GET /api/v1/scim/v2/Users",
        "GET /api/v1/scim/v2/Users/{id}",
        "PATCH /api/v1/scim/v2/Users/{id}",
        "POST /api/v1/scim/v2/Users",
        "PUT /api/v1/scim/v2/Users/{id}",
    ];

    /// <summary>
    /// The host.
    /// </summary>
    private readonly RealPipeline _pipeline = new();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _pipeline.DisposeAsync();

    [Fact]
    public void The_token_opens_the_addresses_of_the_protocol_and_no_other()
    {
        var open = Requests()
            .Where(static r => r.Endpoint.Metadata.GetMetadata<ScimAttribute>() is not null)
            .Select(static r => $"{r.Method} /{r.Endpoint.RoutePattern.RawText!.Trim('/')}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(Addresses, open);
    }

    [Fact]
    public void Every_address_of_the_protocol_belongs_to_the_tokens_and_none_opens_to_an_API_key()
        => Assert.All(
            Requests().Where(static r => r.Endpoint.RoutePattern.RawText!.Contains("scim/v2", StringComparison.OrdinalIgnoreCase)),
            static r =>
            {
                Assert.NotNull(r.Endpoint.Metadata.GetMetadata<ScimAttribute>());
                Assert.False(ApiKeySurface.Allows(r.Method, r.Endpoint));
            });

    /// <summary>
    /// Every method of every endpoint of the host.
    /// </summary>
    /// <returns>The methods with their endpoints.</returns>
    private IEnumerable<(string Method, RouteEndpoint Endpoint)> Requests()
        => _pipeline.Endpoints()
            .SelectMany(static e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Select(method => (method, e)));
}
