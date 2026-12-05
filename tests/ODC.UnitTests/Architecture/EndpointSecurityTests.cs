using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using ODC.Web.Endpoints;
using ODC.Web.Features;
using ODC.Web.Features.Media;
using ODC.Web.Features.Signing;
using ODC.Web.Hosting;
using ODC.Web.Infrastructure;

namespace ODC.UnitTests.Architecture;

/// <summary>
/// Every endpoint of the real host (the same service registration and the same pipeline as <c>Program</c>,
/// <c>UseWebPipeline</c> in Development, so the OpenAPI document and the hub are mapped too; no database connection):
/// deny by default, anonymous only where meant, and the antiforgery token for every state-changing request (OWASP API2 /
/// API5, CSRF). An endpoint mapped without HTTP methods answers every method and counts as <c>*</c>.
/// </summary>
public sealed class EndpointSecurityTests : IAsyncDisposable
{
    /// <summary>
    /// The static files of <c>wwwroot</c> (fingerprinted names change with the content): the signing library's scripts
    /// and the CA certificates it loads before anyone signs in.
    /// </summary>
    private const string PublicFiles = "/lib/eusign/";

    /// <summary>
    /// The endpoints open to anonymous visitors: the sign-in and the account activation, the client's page and its
    /// former addresses, the 404 of unknown API addresses, the health status words and, in Development, the OpenAPI
    /// document with its reference page.
    /// </summary>
    private static readonly HashSet<string> Anonymous =
    [
        "* /api/{**path}",
        "GET /app",
        "GET /app/{**path}",
        "GET /{*path:nonfile}",
        "HEAD /{*path:nonfile}",
        "* /health/live",
        "* /health/ready",
        "GET /openapi/{documentName}.json",
        "GET /scalar/{documentName?}",
        "GET /scalar/scalar.js",
        "GET /scalar/scalar.aspnetcore.js",
        "GET /scalar/favicon.svg",
        "GET /api/v1/auth/context",
        "POST /api/v1/auth/login",
        "GET /api/v1/auth/login/pending",
        "POST /api/v1/auth/login/two-factor",
        "POST /api/v1/auth/login/recovery",
        "GET /api/v1/auth/login/authenticator",
        "POST /api/v1/auth/login/authenticator",
        "POST /api/v1/auth/logout",
        "PUT /api/v1/auth/language",
        "GET /api/v1/auth/activation",
        "POST /api/v1/auth/activation",
        "DELETE /api/v1/auth/activation",
        "POST /api/v1/auth/activation/code",
        "POST /api/v1/auth/activation/password",
    ];

    /// <summary>
    /// State-changing endpoints without the antiforgery token: the relay of public CA messages (OCSP, TSP, CMP) sent by
    /// the signing library, which changes nothing in the cabinet; the 404 of unknown API addresses and the health status
    /// words (any method; nothing changes); the SignalR hub,
    /// which accepts connections of the own origin only and through which the client changes nothing (every change goes
    /// through the API; the only call is the typing signal).
    /// </summary>
    private static readonly HashSet<string> WithoutAntiforgery =
    [
        "POST /api/v1/eusign/proxy",
        "* /api/{**path}",
        "* /api/v1/live",
        "* /api/v1/live/negotiate",
        "* /health/live",
        "* /health/ready",
    ];

    /// <summary>
    /// The empty client folder (<c>Spa:Root</c>): with it the client's fallback page is mapped as in production.
    /// </summary>
    private readonly string _client = Directory.CreateTempSubdirectory("odc-spa-").FullName;

    /// <summary>
    /// The host.
    /// </summary>
    private readonly WebApplication _app;

    /// <summary>
    /// Initializes a new instance of the <see cref="EndpointSecurityTests"/> class.
    /// </summary>
    public EndpointSecurityTests()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(IEndpoint).Assembly.GetName().Name,
            EnvironmentName = Environments.Development,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Database"] = "Host=localhost;Database=odc_never_opened",
            ["Spa:Root"] = _client,
        });
        File.WriteAllText(Path.Combine(_client, "index.html"), "<!doctype html>");
        builder.Services
            .AddApplication()
            .AddInfrastructure(builder.Configuration, builder.Environment)
            .AddWebServices(builder.Configuration);

        _app = builder.Build();
        _app.UseWebPipeline();
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        Directory.Delete(_client, recursive: true);
    }

    [Fact]
    public void The_api_has_endpoints_to_check()
        => Assert.True(Endpoints().Count() > 100);

    [Fact]
    public void Only_the_sign_in_and_the_activation_are_anonymous()
    {
        var anonymous = Endpoints()
            .Where(static e => e.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null && !e.Route.StartsWith(PublicFiles, StringComparison.Ordinal))
            .Select(static e => e.Name)
            .ToHashSet();

        Assert.True(anonymous.SetEquals(Anonymous), $"Unexpected: {string.Join(", ", anonymous.Except(Anonymous))}; missing: {string.Join(", ", Anonymous.Except(anonymous))}");
    }

    [Fact]
    public void Every_other_endpoint_requires_a_signed_in_user()
    {
        var open = Endpoints()
            .Where(static e => e.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null && e.Endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Count == 0)
            .Select(static e => e.Name);

        // The media group relies on the fallback policy (signed-in users), which applies to endpoints without any
        // authorization metadata, and so does the file fallback of the static assets in Development (wwwroot files that
        // are not in the build manifest yet); everything else states it.
        Assert.All(open, static name => Assert.True(name.StartsWith("GET /media/", StringComparison.Ordinal) || name.EndsWith(" /{**path:file}", StringComparison.Ordinal), name));
    }

    [Fact]
    public void Every_state_changing_endpoint_needs_the_antiforgery_token()
    {
        var unprotected = Endpoints()
            .Where(static e => !e.Safe && e.Endpoint.Metadata.GetMetadata<AntiforgeryTokenRequired>() is null)
            .Select(static e => e.Name)
            .ToHashSet();

        Assert.True(unprotected.SetEquals(WithoutAntiforgery), $"Unexpected: {string.Join(", ", unprotected.Except(WithoutAntiforgery))}; missing: {string.Join(", ", WithoutAntiforgery.Except(unprotected))}");
    }

    [Fact]
    public void The_public_files_are_only_the_signing_library_and_its_certificates()
    {
        var files = Endpoints().Where(static e => e.Route.StartsWith(PublicFiles, StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(files);
        Assert.All(files, static e => Assert.True(e.Safe && e.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null, e.Name));
    }

    /// <summary>
    /// Lists the endpoints, one entry per HTTP method.
    /// </summary>
    /// <returns>The endpoints with their names ("METHOD /route"), routes and whether the method is safe.</returns>
    private IEnumerable<(string Name, string Route, bool Safe, RouteEndpoint Endpoint)> Endpoints()
        => from endpoint in ((IEndpointRouteBuilder)_app).DataSources.SelectMany(static s => s.Endpoints).OfType<RouteEndpoint>()
           from method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"]
           let route = "/" + endpoint.RoutePattern.RawText!.Trim('/')
           select ($"{method} {route}", route, HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method), endpoint);
}
