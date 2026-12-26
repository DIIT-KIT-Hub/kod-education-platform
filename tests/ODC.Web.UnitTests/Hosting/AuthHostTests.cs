using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The host of an authentication server (<c>Hosting:Role=Auth</c>) and of the web process beside it: the one signs people in
/// and serves nothing of the cabinet, the other serves the cabinet and holds no key that signs.
/// </summary>
public sealed class AuthHostTests
{
    /// <summary>
    /// The address that answers whatever has none.
    /// </summary>
    private const string CatchAll = "{**path}";

    [Fact]
    public async Task An_authentication_server_answers_the_sign_in_the_profile_and_its_health_alone()
    {
        await using var auth = Pipeline(ProcessRole.Auth);
        var routes = Routes(auth);

        Assert.Contains("/api/v1/auth/login", routes);
        Assert.Contains("/api/v1/auth/context", routes);
        Assert.Contains("/health/ready", routes);
        Assert.DoesNotContain("/api/v1/profile/photo", routes);
        Assert.All(routes, static route => Assert.True(
            route is "/health/live" or "/health/ready" or CatchAll
                || route.StartsWith("/api/v1/auth", StringComparison.Ordinal)
                || route.StartsWith("/api/v1/profile", StringComparison.Ordinal)
                || route.StartsWith("/api/v1/sign-in-providers", StringComparison.Ordinal),
            route));
    }

    [Fact]
    public async Task An_address_an_authentication_server_does_not_have_reads_no_sign_in()
    {
        await using var auth = Pipeline(ProcessRole.Auth);

        var fallback = Assert.Single(auth.Endpoints(), static e => e.RoutePattern.RawText == CatchAll);

        Assert.NotNull(fallback.Metadata.GetMetadata<WithoutSignInAttribute>());
    }

    [Fact]
    public async Task Only_the_authentication_server_has_the_key_that_signs()
    {
        await using var auth = Pipeline(ProcessRole.Auth);
        await using var web = Pipeline(ProcessRole.Web);

        // Not resolved on the authentication server: without a configured key it would write one into App_Data/keys.
        Assert.Contains(auth.Registrations, static d => d.ServiceType == typeof(JwtSigningKey));
        Assert.Throws<InvalidOperationException>(() => web.App.Services.GetRequiredService<JwtSigningKey>());
    }

    [Fact]
    public async Task An_authentication_server_knows_the_schemes_a_request_may_name()
    {
        await using var auth = Pipeline(ProcessRole.Auth);
        await using var web = Pipeline(ProcessRole.Web);

        // The scheme of a request is chosen by its header: one that is not registered would be a 500 instead of a 401.
        Assert.Equal(await SchemesAsync(web), await SchemesAsync(auth));
    }

    [Fact]
    public async Task A_web_process_serves_the_photo_and_refuses_the_other_addresses_of_the_authentication_server()
    {
        await using var web = Pipeline(ProcessRole.Web);
        var own = web.Endpoints()
            .Where(static e => e.RoutePattern.RawText is { } route
                && (route.StartsWith("/api/v1/auth", StringComparison.Ordinal)
                    || route.StartsWith("/api/v1/profile", StringComparison.Ordinal)
                    || route.StartsWith("/api/v1/sign-in-providers", StringComparison.Ordinal)))
            .ToLookup(static e => e.RoutePattern.RawText!, StringComparer.Ordinal);

        Assert.Equal(
            ["/api/v1/auth/{**path}", "/api/v1/profile/photo", "/api/v1/profile/{**path}", "/api/v1/sign-in-providers/{**path}"],
            own.Select(static g => g.Key).Order(StringComparer.Ordinal));
        Assert.All(
            own.Where(static g => g.Key.EndsWith("{**path}", StringComparison.Ordinal)),
            static g => Assert.NotNull(Assert.Single(g).Metadata.GetMetadata<WithoutSignInAttribute>()));
    }

    /// <summary>
    /// Builds the host with a role.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <returns>The host; the caller disposes of it.</returns>
    private static RealPipeline Pipeline(ProcessRole role)
        => new(new Dictionary<string, string?>(StringComparer.Ordinal) { [ProcessRoles.SettingKey] = role.ToString() });

    /// <summary>
    /// Lists the addresses of a host.
    /// </summary>
    /// <param name="pipeline">The host.</param>
    /// <returns>The routes.</returns>
    private static List<string> Routes(RealPipeline pipeline)
        => [.. pipeline.Endpoints().Select(static e => e.RoutePattern.RawText!).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// Lists the authentication schemes of a host.
    /// </summary>
    /// <param name="pipeline">The host.</param>
    /// <returns>Their names in order.</returns>
    private static async Task<List<string>> SchemesAsync(RealPipeline pipeline)
    {
        var schemes = await pipeline.App.Services.GetRequiredService<IAuthenticationSchemeProvider>().GetAllSchemesAsync();
        return [.. schemes.Select(static s => s.Name).Order(StringComparer.Ordinal)];
    }
}
