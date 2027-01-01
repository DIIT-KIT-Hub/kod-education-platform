using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;

namespace ODC.ArchitectureTests.Api;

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
    /// The endpoints open to anonymous visitors: the sign-in and the account activation, the language of the public pages (a
    /// cookie of the browser and nothing else), the client's page and its
    /// former addresses, the renewal of a sign-in bound to its device (its access cookie is over; the refresh cookie and a
    /// signature with the device's key say who it is), the public facts of a document for whoever holds a copy with its code (160 random bits,
    /// the same 404 for whatever leads nowhere), whether the cabinet is under maintenance (only what is announced: whoever cannot sign in
    /// then has to know why), what the signing library needs to sign a visitor's own file (the public trust list and the relay to
    /// the providers, in a lane and within limits of their own), the 404 of unknown API addresses and of any other address nothing answers at, the health status words and, in Development, the OpenAPI
    /// document with its reference page.
    /// </summary>
    private static readonly HashSet<string> Anonymous =
    [
        "* /api/{**path}",
        "GET /app",
        "GET /app/{**path}",
        "GET /{*path:nonfile}",
        "HEAD /{*path:nonfile}",
        "* /{**path}",
        "* /health/live",
        "* /health/ready",
        "POST /csp-reports",
        "GET /openapi/{documentName}.json",
        "GET /scalar/{documentName?}",
        "GET /scalar/scalar.js",
        "GET /scalar/scalar.aspnetcore.js",
        "GET /scalar/favicon.svg",
        "GET /api/v1/public-signing/eusign/providers",
        "GET /api/v1/public-signing/eusign/certificates",
        "GET /api/v1/public-signing/eusign/proxy",
        "POST /api/v1/public-signing/eusign/proxy",
        "GET /api/v1/external-signing/info",
        "GET /api/v1/external-signing/session",
        "DELETE /api/v1/external-signing/session",
        "POST /api/v1/external-signing/code",
        "GET /api/v1/auth/context",
        "POST /api/v1/auth/login",
        "POST /api/v1/auth/login/passkey/options",
        "POST /api/v1/auth/login/passkey",
        "GET /api/v1/auth/login/pending",
        "POST /api/v1/auth/login/two-factor",
        "POST /api/v1/auth/login/recovery",
        "GET /api/v1/auth/login/authenticator",
        "POST /api/v1/auth/login/authenticator",
        "POST /api/v1/auth/login/authenticator/email-code",
        "POST /api/v1/auth/login/authenticator/email-code/confirmation",
        "POST /api/v1/auth/logout",
        "GET /api/v1/auth/sso/providers",
        "POST /api/v1/auth/sso/{id:guid}/start",
        "GET /api/v1/auth/sso/callback",
        "GET /api/v1/auth/sso/saml/metadata",
        "POST /api/v1/auth/sso/saml/acs",
        "POST /api/v1/auth/session/renewal",
        "POST /api/v1/auth/language",
        "GET /api/v1/auth/activation",
        "POST /api/v1/auth/activation",
        "DELETE /api/v1/auth/activation",
        "POST /api/v1/auth/activation/code",
        "POST /api/v1/auth/activation/password",
        "GET /api/v1/notifications/unsubscribe",
        "POST /api/v1/notifications/unsubscribe",
        "GET /api/v1/verification/{code}",
        "GET /api/v1/maintenance",
    ];

    /// <summary>
    /// State-changing endpoints without the antiforgery token: the 404 of unknown addresses and the health status
    /// words (any method; nothing changes); the SignalR hub,
    /// which accepts connections of the own origin only and through which the client changes nothing (every change goes
    /// through the API; the only call is the typing signal); the answer of a SAML provider, which the provider's page posts: it counts
    /// only for the request an encrypted cookie of this very browser names; and the two addresses only the browser itself calls, for a sign-in bound to its
    /// device: their proof is a signature over a challenge issued to that very sign-in, and its cookies are SameSite=Strict.
    /// </summary>
    private static readonly HashSet<string> WithoutAntiforgery =
    [
        "* /api/{**path}",
        "* /{**path}",
        "* /api/v1/live",
        "* /api/v1/live/negotiate",
        "* /health/live",
        "* /health/ready",
        "POST /csp-reports",
        "POST /api/v1/auth/session/binding",
        "POST /api/v1/auth/session/renewal",
        "POST /api/v1/auth/sso/saml/acs",
        "POST /api/v1/notifications/unsubscribe",
    ];

    /// <summary>
    /// The anonymous endpoints outside the sign-in that read the sign-in when there is one, with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> ReadingTheSignIn = new(StringComparer.Ordinal)
    {
        ["GET /api/v1/maintenance"] = "it tells a platform administrator that they manage the maintenance and whether their sign-in works during it",
    };

    /// <summary>
    /// The host.
    /// </summary>
    private readonly RealPipeline _pipeline = new();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _pipeline.DisposeAsync();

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

        // The file fallback of the static assets in Development (wwwroot files that are not in the build manifest yet)
        // relies on the fallback policy (signed-in users), which applies to endpoints without any authorization metadata;
        // everything else states it.
        Assert.All(open, static name => Assert.True(name.EndsWith(" /{**path:file}", StringComparison.Ordinal), name));
    }

    [Fact]
    public void Every_state_changing_endpoint_needs_the_antiforgery_token()
    {
        var unprotected = Endpoints()
            .Where(static e => !e.Safe && (e.Endpoint.Metadata.GetMetadata<AntiforgeryTokenRequired>() is null || e.Endpoint.Metadata.GetMetadata<WithoutAntiforgeryAttribute>() is not null))
            .Select(static e => e.Name)
            .ToHashSet();

        Assert.True(unprotected.SetEquals(WithoutAntiforgery), $"Unexpected: {string.Join(", ", unprotected.Except(WithoutAntiforgery))}; missing: {string.Join(", ", WithoutAntiforgery.Except(unprotected))}");
    }

    /// <summary>
    /// Audit RATE-03: the cookies of a request to the client's page, a file or a health word are not read, so none of them
    /// asks the database or renews a token. Everything else outside the API needs a reason to be on the list, and an anonymous
    /// address of the API that does read the sign-in is in <see cref="ReadingTheSignIn"/>.
    /// </summary>
    [Fact]
    public void The_pages_and_files_outside_the_api_read_no_sign_in()
    {
        var reading = Endpoints()
            .Where(static e => e.Endpoint.Metadata.GetMetadata<WithoutSignInAttribute>() is null && e.Endpoint.Metadata.GetMetadata<ExternalSignerAttribute>() is null && e.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(static e => e.Name)
            .Where(static name => !name.Contains(" /api/v1/auth/", StringComparison.Ordinal) && !name.Contains(" /openapi/", StringComparison.Ordinal) && !name.Contains(" /scalar/", StringComparison.Ordinal));

        Assert.Equal(ReadingTheSignIn.Keys, reading);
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
        => from endpoint in _pipeline.Endpoints()
           from method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"]
           let route = "/" + endpoint.RoutePattern.RawText!.Trim('/')
           select ($"{method} {route}", route, HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method), endpoint);
}
