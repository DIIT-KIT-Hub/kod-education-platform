using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Integrations.ApiKeys.Services;

namespace ODC.Modules.Integrations.UnitTests.ApiKeys;

/// <summary>
/// The addresses open to keys, held against the endpoints of the real host.
/// </summary>
public sealed class ApiKeySurfaceTests : IAsyncDisposable
{
    /// <summary>
    /// The host.
    /// </summary>
    private readonly RealPipeline _pipeline = new();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _pipeline.DisposeAsync();

    [Fact]
    public void Every_address_of_the_list_is_an_endpoint_and_no_other_is_open()
    {
        var open = Requests()
            .Where(static r => ApiKeySurface.Allows(r.Method, r.Endpoint))
            .Select(static r => $"{r.Method} /{r.Endpoint.RoutePattern.RawText!.Trim('/')}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(ApiKeySurface.Addresses.Order(StringComparer.Ordinal), open);
    }

    [Theory]
    [InlineData("/api/v1/auth/")]
    [InlineData("/api/v1/profile")]
    [InlineData("/api/v1/integrations/")]
    [InlineData("/api/v1/eusign/")]
    [InlineData("/api/v1/signing/")]
    [InlineData("/api/v1/live")]
    [InlineData("/api/v1/users")]
    [InlineData("/api/v1/chats")]
    [InlineData("/api/v1/organizations")]
    public void The_sign_in_the_keys_the_relay_and_the_administration_are_closed(string prefix)
        => Assert.DoesNotContain(ApiKeySurface.Addresses, a => a.Split(' ')[1].StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void No_open_address_signs_a_document()
        => Assert.DoesNotContain(ApiKeySurface.Addresses, static a => a.EndsWith("/signing-session", StringComparison.Ordinal) || a == "POST /api/v1/documents/{id:guid}/signatures" || a.EndsWith("/rejections", StringComparison.Ordinal));

    /// <summary>
    /// Every method of every endpoint of the host.
    /// </summary>
    /// <returns>The methods with their endpoints.</returns>
    private IEnumerable<(string Method, RouteEndpoint Endpoint)> Requests()
        => _pipeline.App.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .SelectMany(static e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Select(method => (method, e)));
}
