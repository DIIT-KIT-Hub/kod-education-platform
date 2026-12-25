using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.UnitTests.External;

/// <summary>
/// The addresses open to a person without an account, held against the endpoints of the real host.
/// </summary>
public sealed class ExternalSurfaceTests : IAsyncDisposable
{
    /// <summary>
    /// The host.
    /// </summary>
    private readonly RealPipeline _pipeline = new();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _pipeline.DisposeAsync();

    [Fact]
    public void The_list_and_the_marked_endpoints_are_the_same_addresses()
    {
        var expected = ExternalSurface.Addresses.Order(StringComparer.Ordinal).ToList();

        Assert.Equal(expected, NamesOf(static r => ExternalSurface.Allows(r.Method, r.Endpoint)));
        Assert.Equal(expected, NamesOf(static r => r.Endpoint.Metadata.GetMetadata<ExternalSignerAttribute>() is not null));
    }

    [Fact]
    public void Every_address_is_of_the_signing_without_an_account()
        => Assert.All(ExternalSurface.Addresses, static a => Assert.StartsWith("/api/v1/external-signing/", a.Split(' ')[1], StringComparison.Ordinal));

    /// <summary>
    /// The names of some requests of the host.
    /// </summary>
    /// <param name="chosen">Which of them.</param>
    /// <returns>The names, in order.</returns>
    private List<string> NamesOf(Func<(string Method, RouteEndpoint Endpoint), bool> chosen)
        => _pipeline.Endpoints()
            .SelectMany(static e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Select(method => (Method: method, Endpoint: e)))
            .Where(chosen)
            .Select(static r => $"{r.Method} /{r.Endpoint.RoutePattern.RawText!.Trim('/')}")
            .Order(StringComparer.Ordinal)
            .ToList();
}
