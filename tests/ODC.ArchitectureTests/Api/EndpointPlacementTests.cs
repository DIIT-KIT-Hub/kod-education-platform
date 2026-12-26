using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using ODC.Platform.Endpoints;
using ODC.Platform.Modules;

namespace ODC.ArchitectureTests.Api;

/// <summary>
/// The addresses of a cabinet split into an authentication server and a web process: the proxy
/// (<c>deploy/nginx/odc.conf</c>) sends each address to the process that maps it. A module that gives the authentication
/// server a new address outside the expressions of the proxy, or the web process one inside them, fails here and not as a 404
/// in production.
/// </summary>
public sealed partial class EndpointPlacementTests
{
    /// <summary>
    /// The upstream of the authentication server in the proxy's configuration.
    /// </summary>
    private const string AuthUpstream = "odc_auth";

    /// <summary>
    /// What each address of a host may stand behind: the default organization and one named in the address.
    /// </summary>
    private static readonly string[] Prefixes = [string.Empty, "/o/ORG"];

    [Fact]
    public async Task The_proxy_sends_every_address_to_the_process_that_answers_it()
    {
        var locations = Locations();
        await using var auth = Pipeline(ProcessRole.Auth);
        await using var web = Pipeline(ProcessRole.Web);
        var authRoutes = Api(auth);
        var webRoutes = Api(web);

        Assert.NotEmpty(authRoutes);
        Assert.NotEmpty(webRoutes);
        Assert.Empty(Reached(authRoutes, locations).Where(static r => r.Upstream != AuthUpstream).Select(static r => r.Address));
        Assert.Empty(Reached(webRoutes, locations).Where(static r => r.Upstream == AuthUpstream).Select(static r => r.Address));
    }

    [Theory]
    [InlineData("/api/v1/profile/photo", false)]
    [InlineData("/api/v1/profile/photo/", false)]
    [InlineData("/API/V1/Profile/Photo", false)]
    [InlineData("/api/v1/profile/photos", true)]
    [InlineData("/api/v1/profile", true)]
    [InlineData("/api/v1/authors", false)]
    [InlineData("/api/v1/documents/auth", false)]
    [InlineData("/news/api/v1/auth/login", false)]
    public void The_expressions_of_the_proxy_take_whole_segments(string path, bool toAuth)
        => Assert.All(Prefixes, prefix => Assert.Equal(toAuth, UpstreamOf(prefix + path, Locations()) == AuthUpstream));

    [Fact]
    public async Task One_process_that_does_everything_answers_what_both_answer_and_nothing_twice()
    {
        await using var all = Pipeline(ProcessRole.All);
        await using var auth = Pipeline(ProcessRole.Auth);
        await using var web = Pipeline(ProcessRole.Web);

        Assert.Empty(Api(auth).Intersect(Api(web), StringComparer.Ordinal));
        Assert.Equal(Api(auth).Concat(Api(web)).Order(StringComparer.Ordinal), Api(all).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Only_the_identity_module_reaches_the_directories_and_the_sign_in_providers()
    {
        // Both speak with the passwords and codes of people: outside their module, whose work is the authentication server's,
        // nobody can even name them (ModuleArchitectureTests holds the internals to the tests).
        var clients = ServerAssemblies.Types().Where(static t => t.Name is "ILdapClient" or "SsoClient").ToList();

        Assert.Equal(2, clients.Count);
        Assert.All(clients, static type =>
        {
            Assert.Equal("Identity", ServerAssemblies.ModuleOf(type));
            Assert.False(type.IsVisible);
        });
    }

    /// <summary>
    /// Builds the host with a role.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <returns>The host; the caller disposes of it.</returns>
    private static RealPipeline Pipeline(ProcessRole role)
        => new(new Dictionary<string, string?>(StringComparer.Ordinal) { [ProcessRoles.SettingKey] = role.ToString() });

    /// <summary>
    /// Lists the addresses the modules gave a host, each with its methods.
    /// </summary>
    /// <param name="pipeline">The host.</param>
    /// <returns>The addresses, such as <c>GET /api/v1/auth/context</c>.</returns>
    private static List<string> Api(RealPipeline pipeline)
        =>
        [
            .. pipeline.Endpoints()
                .Where(static e => EndpointParameters.HandlerOf(e)?.DeclaringType is { } type && typeof(IEndpoint).IsAssignableFrom(type))
                .Select(static e => $"{string.Join(',', e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [])} /{e.RoutePattern.RawText!.Trim('/')}"),
        ];

    /// <summary>
    /// Finds where the proxy sends the addresses, of the default organization and of one in the address.
    /// </summary>
    /// <param name="addresses">The addresses with their methods.</param>
    /// <param name="locations">The locations of the proxy.</param>
    /// <returns>Each address with its upstream.</returns>
    private static IEnumerable<(string Address, string? Upstream)> Reached(IEnumerable<string> addresses, List<(Regex Path, string? Upstream)> locations)
        => from address in addresses
           from prefix in Prefixes
           select ($"{address} ({prefix})", UpstreamOf(prefix + address[(address.IndexOf(' ', StringComparison.Ordinal) + 1)..], locations));

    /// <summary>
    /// Finds the upstream of a path: the first expression that matches wins, as in nginx.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="locations">The locations of the proxy.</param>
    /// <returns>The upstream, or <see langword="null"/> for the cabinet's usual one.</returns>
    private static string? UpstreamOf(string path, List<(Regex Path, string? Upstream)> locations)
        => locations.FirstOrDefault(l => l.Path.IsMatch(path)).Upstream;

    /// <summary>
    /// Reads the expressions of the proxy in their order.
    /// </summary>
    /// <returns>Each with the upstream its line names; a location of several lines names none here.</returns>
    private static List<(Regex Path, string? Upstream)> Locations()
    {
        var file = File.ReadAllText(Path.Combine(ServerAssemblies.RepositoryRoot(), "deploy", "nginx", "odc.conf"));
        var locations = LocationPattern().Matches(file)
            .Select(static m => (
                new Regex(m.Groups["path"].Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1)),
                m.Groups["upstream"].Success ? m.Groups["upstream"].Value : null))
            .ToList();

        // Every use of the upstream is one this test reads: another one, in a location of several lines, would go unseen.
        var uses = file.Split('\n').Count(static line => line.Contains($"proxy_pass http://{AuthUpstream}", StringComparison.Ordinal));
        Assert.Equal(1, uses);
        Assert.Single(locations, static l => l.Item2 == AuthUpstream);
        return locations;
    }

    /// <summary>
    /// A location of the proxy with a regular expression, and its upstream when the whole of it stands on one line.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"^[ \t]*location ~\* (?<path>\S+) \{([ \t]*proxy_pass http://(?<upstream>\w+);[ \t]*\})?", RegexOptions.Multiline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LocationPattern();
}
