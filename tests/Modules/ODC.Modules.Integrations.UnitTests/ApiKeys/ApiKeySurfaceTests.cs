using Microsoft.AspNetCore.Routing;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.SharedKernel.Security;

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

    [Fact]
    public void Every_open_address_is_within_the_reach_of_some_scope()
    {
        // The documentation promised two lists of the pages that manage the structure: their permission is no scope, so every
        // key was refused there.
        var unreachable = Requests()
            .Where(static r => ApiKeySurface.Allows(r.Method, r.Endpoint))
            .Where(static r => r.Endpoint.Metadata.OfType<RequirePermissionAttribute>().Any(static a => !a.Permissions.Any(static p => ApiKeyScopes.All.Contains(p, StringComparer.Ordinal))))
            .Select(static r => $"{r.Method} /{r.Endpoint.RoutePattern.RawText!.Trim('/')}")
            .ToList();

        Assert.Empty(unreachable);
        Assert.Contains("GET /api/v1/organization-units", (IReadOnlySet<string>)ApiKeySurface.Addresses);
        Assert.DoesNotContain("GET /api/v1/organization-units/list", (IReadOnlySet<string>)ApiKeySurface.Addresses);
        Assert.DoesNotContain("GET /api/v1/organization-units/options", (IReadOnlySet<string>)ApiKeySurface.Addresses);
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
    [InlineData("/api/v1/verification")]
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
        => _pipeline.Endpoints()
            .SelectMany(static e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Select(method => (method, e)));
}
