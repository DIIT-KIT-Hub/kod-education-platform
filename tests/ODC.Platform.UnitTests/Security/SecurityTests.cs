using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Security;
using ODC.SharedKernel.Security;

namespace ODC.Platform.UnitTests.Security;

/// <summary>
/// The security middleware and policies: response headers (CSP), the mandatory profile photo, permission
/// policies and the current user.
/// </summary>
public sealed class SecurityTests
{
    [Fact]
    public async Task Every_response_carries_a_strict_content_security_policy_and_the_hardening_headers()
    {
        var context = Context("/documents", https: true, host: "odc.example.com");

        await new SecurityHeadersMiddleware(static _ => Task.CompletedTask).InvokeAsync(context);
        await StartResponse(context);

        var headers = context.Response.Headers;
        var csp = headers.ContentSecurityPolicy.ToString();
        Assert.Contains("default-src 'self'", csp, StringComparison.Ordinal);
        Assert.Contains("script-src 'self';", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-eval", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("script-src 'self' 'unsafe-inline'", csp, StringComparison.Ordinal);
        Assert.Contains("style-src 'self';", csp, StringComparison.Ordinal);
        Assert.Contains("style-src-attr 'unsafe-inline'", csp, StringComparison.Ordinal);
        Assert.Contains("connect-src 'self';", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("odc.example.com", csp, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("object-src 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("base-uri 'none'", csp, StringComparison.Ordinal);
        Assert.EndsWith("report-uri /csp-reports; report-to csp", csp, StringComparison.Ordinal);
        Assert.Equal("csp=\"/csp-reports\"", headers["Reporting-Endpoints"].ToString());

        // Trusted Types are only reported: nothing of the page has been tried under them.
        Assert.DoesNotContain("trusted-types", csp, StringComparison.Ordinal);
        Assert.Equal("require-trusted-types-for 'script'; report-uri /csp-reports; report-to csp", headers.ContentSecurityPolicyReportOnly.ToString());
        Assert.Equal("nosniff", headers.XContentTypeOptions.ToString());
        Assert.Equal("DENY", headers.XFrameOptions.ToString());
        Assert.Equal("strict-origin-when-cross-origin", headers["Referrer-Policy"].ToString());
        Assert.Equal("camera=(), microphone=(), geolocation=(), payment=(), usb=()", headers["Permissions-Policy"].ToString());
        Assert.Equal("same-origin", headers["Cross-Origin-Opener-Policy"].ToString());
        Assert.Equal("same-origin", headers["Cross-Origin-Resource-Policy"].ToString());
    }

    [Theory]
    [InlineData(StatusCodes.Status401Unauthorized, null, BearerChallenge.Plain)]
    [InlineData(StatusCodes.Status401Unauthorized, BearerChallenge.InvalidToken, BearerChallenge.InvalidToken)]
    [InlineData(StatusCodes.Status403Forbidden, null, "")]
    [InlineData(StatusCodes.Status200OK, null, "")]
    public async Task Every_401_names_its_challenge_and_no_other_answer_does(int status, string? written, string expected)
    {
        var context = Context("/api/v1/documents", https: true, host: "odc.example.com");

        await new SecurityHeadersMiddleware(_ =>
        {
            context.Response.StatusCode = status;
            if (written is not null)
            {
                context.Response.Headers.WWWAuthenticate = written;
            }

            return Task.CompletedTask;
        }).InvokeAsync(context);
        await StartResponse(context);

        Assert.Equal(expected, context.Response.Headers.WWWAuthenticate.ToString());
    }

    [Theory]
    [InlineData(StatusCodes.Status413PayloadTooLarge, "HTTP/1.1", "close")]
    [InlineData(StatusCodes.Status413PayloadTooLarge, "HTTP/2", "")]
    [InlineData(StatusCodes.Status400BadRequest, "HTTP/1.1", "")]
    [InlineData(StatusCodes.Status200OK, "HTTP/1.1", "")]
    public async Task A_body_refused_for_its_size_ends_the_connection_it_came_on(int status, string protocol, string expected)
    {
        var context = Context("/csp-reports", https: true, host: "odc.example.com");
        context.Request.Protocol = protocol;

        await new SecurityHeadersMiddleware(_ =>
        {
            context.Response.StatusCode = status;
            return Task.CompletedTask;
        }).InvokeAsync(context);
        await StartResponse(context);

        Assert.Equal(expected, context.Response.Headers.Connection.ToString());
    }

    [Theory]
    [InlineData(true, false, "odc.example.com", true, "max-age=31536000; includeSubDomains")]
    [InlineData(true, true, "odc.example.com", true, "max-age=31536000; includeSubDomains; preload")]
    [InlineData(false, false, "odc.example.com", true, "max-age=31536000")]
    [InlineData(true, false, "odc.example.com", false, "")]
    [InlineData(true, false, "localhost", true, "")]
    public async Task Https_only_is_told_also_by_an_answer_whose_headers_were_cleared(bool subdomains, bool preload, string host, bool https, string expected)
    {
        var context = Context("/documents", https, host);
        var options = Options.Create(new HstsOptions { MaxAge = TimeSpan.FromDays(365), IncludeSubDomains = subdomains, Preload = preload });

        // As the exception handler does before it writes its answer (review PIPE-07).
        await new StrictTransportSecurityMiddleware(
            static http =>
            {
                http.Response.Headers.Clear();
                return Task.CompletedTask;
            },
            options).InvokeAsync(context);
        await StartResponse(context);

        Assert.Equal(expected, context.Response.Headers.StrictTransportSecurity.ToString());
    }

    [Fact]
    public async Task The_policy_does_not_depend_on_the_host_of_the_request()
    {
        var context = Context("/", https: false, host: "evil.example:5000");

        await new SecurityHeadersMiddleware(static _ => Task.CompletedTask).InvokeAsync(context);
        await StartResponse(context);

        Assert.Equal(SecurityHeadersMiddleware.ContentSecurityPolicy, context.Response.Headers.ContentSecurityPolicy.ToString());
    }

    [Theory]
    [InlineData("/assets/workers/eusign.worker-AbC123.js")]
    [InlineData("/ASSETS/Workers/eusign.worker-AbC123.js")]
    public async Task A_worker_runs_scripts_only_from_blob_urls_and_talks_only_to_the_site(string path)
    {
        var context = Context(path, https: true, host: "odc.example.com");

        await new SecurityHeadersMiddleware(static _ => Task.CompletedTask).InvokeAsync(context);
        await StartResponse(context);

        var csp = context.Response.Headers.ContentSecurityPolicy.ToString();
        Assert.Equal(SecurityHeadersMiddleware.WorkerContentSecurityPolicy, csp);
        Assert.Empty(context.Response.Headers.ContentSecurityPolicyReportOnly.ToString());
        Assert.Contains("default-src 'none';", csp, StringComparison.Ordinal);
        Assert.Contains("script-src blob:;", csp, StringComparison.Ordinal);
        Assert.Contains("connect-src 'self';", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("'self' blob:", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe", csp, StringComparison.Ordinal);
        Assert.Equal("nosniff", context.Response.Headers.XContentTypeOptions.ToString());
    }

    [Theory]
    [InlineData("/assets/pdf/pdf.worker.min-AbC123.js")]
    [InlineData("/ASSETS/Pdf/pdf.worker.min-AbC123.js")]
    public async Task The_worker_that_reads_a_pdf_reaches_nothing_and_loads_no_script(string path)
    {
        var context = Context(path, https: true, host: "odc.example.com");

        await new SecurityHeadersMiddleware(static _ => Task.CompletedTask).InvokeAsync(context);
        await StartResponse(context);

        var csp = context.Response.Headers.ContentSecurityPolicy.ToString();
        Assert.Equal(SecurityHeadersMiddleware.PdfWorkerContentSecurityPolicy, csp);
        Assert.Contains("default-src 'none';", csp, StringComparison.Ordinal);
        Assert.Contains("script-src 'wasm-unsafe-eval';", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("connect-src", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("'self'", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("blob:", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("'unsafe-eval'", csp, StringComparison.Ordinal);
        Assert.Equal("nosniff", context.Response.Headers.XContentTypeOptions.ToString());
    }

    [Theory]
    [InlineData("/push-worker.js")]
    [InlineData("/Push-Worker.js")]
    public async Task The_worker_of_the_notifications_reaches_nothing_and_loads_no_script(string path)
    {
        var context = Context(path, https: true, host: "odc.example.com");

        await new SecurityHeadersMiddleware(static _ => Task.CompletedTask).InvokeAsync(context);
        await StartResponse(context);

        var csp = context.Response.Headers.ContentSecurityPolicy.ToString();
        Assert.Equal(SecurityHeadersMiddleware.PushWorkerContentSecurityPolicy, csp);
        Assert.Contains("default-src 'none';", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("connect-src", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("script-src", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe", csp, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/push-worker.js.map")]
    [InlineData("/assets/index-AbC123.js")]
    [InlineData("/assets/workersx/a.js")]
    [InlineData("/assets/pdfx/a.js")]
    [InlineData("/lib/eusign/euscp.ex.js")]
    public async Task Other_scripts_keep_the_page_policy_without_blob_scripts(string path)
    {
        var context = Context(path, https: true, host: "odc.example.com");

        await new SecurityHeadersMiddleware(static _ => Task.CompletedTask).InvokeAsync(context);
        await StartResponse(context);

        Assert.Equal(SecurityHeadersMiddleware.ContentSecurityPolicy, context.Response.Headers.ContentSecurityPolicy.ToString());
        Assert.DoesNotContain("blob:;", SecurityHeadersMiddleware.ContentSecurityPolicy.Split("script-src")[1].Split(';')[0] + ";", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/api/v1/documents", null, "no-store")]
    [InlineData("/api/v1/documents/1/file", "private, max-age=60", "private, max-age=60")]
    [InlineData("/documents", null, "")]
    public async Task Api_answers_are_not_cached_unless_the_endpoint_chose(string path, string? endpointChoice, string expected)
    {
        var context = Context(path, https: true, host: "odc.example.com");

        await new SecurityHeadersMiddleware(http =>
        {
            if (endpointChoice is not null)
            {
                http.Response.Headers.CacheControl = endpointChoice;
            }

            return Task.CompletedTask;
        }).InvokeAsync(context);
        await StartResponse(context);

        Assert.Equal(expected, context.Response.Headers.CacheControl.ToString());
    }

    [Theory]
    [InlineData("/api/v1/documents", false)]
    [InlineData("/API/v1/news", false)]
    [InlineData("/api/v1/auth/context", true)]
    [InlineData("/api/v1/profile/photo", true)]
    [InlineData("/documents", true)]
    [InlineData("/media/abc", true)]
    public async Task A_user_without_a_photo_reaches_only_the_sign_in_the_photo_and_the_pages(string path, bool allowed)
    {
        var context = Context(path, user: User(photo: null));
        var reached = false;

        await new AccountSetupMiddleware(_ =>
        {
            reached = true;
            return Task.CompletedTask;
        }).InvokeAsync(context);

        Assert.Equal(allowed, reached);
        if (!allowed)
        {
            Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
            using var problem = System.Text.Json.JsonDocument.Parse(await Body(context));
            Assert.Contains("фото профілю", problem.RootElement.GetProperty("title").GetString(), StringComparison.Ordinal);
            Assert.Equal("account_setup_required", problem.RootElement.GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task A_user_with_a_photo_and_a_visitor_pass_through()
    {
        var withPhoto = Context("/api/v1/documents", user: User(photo: Guid.NewGuid()));
        var visitor = Context("/api/v1/documents");
        var passed = 0;
        var middleware = new AccountSetupMiddleware(_ =>
        {
            passed++;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(withPhoto);
        await middleware.InvokeAsync(visitor);

        Assert.Equal(2, passed);
    }

    [Fact]
    public async Task A_permission_policy_needs_a_signed_in_user_with_any_of_its_permissions()
    {
        var provider = new PermissionPolicyProvider(Options.Create(new AuthorizationOptions()));
        var attribute = new RequirePermissionAttribute("users.manage", "users.view");
        var policy = await provider.GetPolicyAsync(attribute.Policy!);

        Assert.NotNull(policy);
        Assert.Equal(["users.manage", "users.view"], attribute.Permissions);
        var requirement = Assert.Single(policy.Requirements.OfType<PermissionRequirement>());
        Assert.Equal(["users.manage", "users.view"], requirement.Permissions);
        Assert.Contains(policy.Requirements, static r => r is Microsoft.AspNetCore.Authorization.Infrastructure.DenyAnonymousAuthorizationRequirement);

        Assert.True(await Allowed(requirement, User(photo: null, "users.view")));
        Assert.False(await Allowed(requirement, User(photo: null, "chats.use")));
        Assert.False(await Allowed(requirement, new ClaimsPrincipal(new ClaimsIdentity())));
    }

    [Fact]
    public async Task Other_policies_are_left_to_the_default_provider()
    {
        var options = new AuthorizationOptions();
        options.AddPolicy("named", static p => p.RequireRole("x"));
        var provider = new PermissionPolicyProvider(Options.Create(options));

        Assert.NotNull(await provider.GetPolicyAsync("named"));
        Assert.Null(await provider.GetPolicyAsync("unknown"));
    }

    [Fact]
    public void The_current_user_is_read_from_the_token_claims()
    {
        var id = Guid.NewGuid();
        var photo = Guid.NewGuid();
        var principal = User(photo, "documents.view", "chats.use");
        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim(AppClaimTypes.Subject, id.ToString()));
        var context = Context("/api/v1/profile", user: principal);
        context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.1.2.3");
        var user = new CurrentUser(new HttpContextAccessor { HttpContext = context });

        Assert.True(user.IsAuthenticated);
        Assert.Equal(id, user.Id);
        Assert.Equal("Шевченко Тарас", user.DisplayName);
        Assert.Equal("10.1.2.3", user.IpAddress);
        Assert.True(user.Has("chats.use"));
        Assert.False(user.Has("users.manage"));
        Assert.Equal(photo, principal.PhotoId);
        Assert.True(principal.HasAnyPermission("users.manage", "chats.use"));
        Assert.False(principal.HasAnyPermission("users.manage"));
        Assert.Equal("Тарас", principal.ShortName);
    }

    [Fact]
    public void A_visitor_has_no_identity_and_no_permissions()
    {
        var user = new CurrentUser(new HttpContextAccessor { HttpContext = Context("/") });

        Assert.False(user.IsAuthenticated);
        Assert.Null(user.Id);
        Assert.Null(user.DisplayName);
        Assert.Empty(user.Permissions);
        Assert.Null(new CurrentUser(new HttpContextAccessor()).IpAddress);
    }

    /// <summary>
    /// Builds a request.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="https">Whether the request is HTTPS.</param>
    /// <param name="host">The host.</param>
    /// <param name="user">The signed-in user.</param>
    /// <param name="services">The request services.</param>
    /// <returns>The context with a readable body.</returns>
    private static DefaultHttpContext Context(string path, bool https = true, string host = "localhost", ClaimsPrincipal? user = null, IServiceProvider? services = null)
    {
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(new StartableResponse());
        context.RequestServices = services ?? new ServiceCollection().AddLogging().BuildServiceProvider();
        context.Request.Path = path;
        context.Request.Scheme = https ? "https" : "http";
        context.Request.Host = new HostString(host);
        context.Response.Body = new MemoryStream();
        if (user is not null)
        {
            context.User = user;
        }

        return context;
    }

    /// <summary>
    /// A signed-in user with a full name, an optional photo and permissions.
    /// </summary>
    /// <param name="photo">The photo.</param>
    /// <param name="permissions">The permissions.</param>
    /// <returns>The principal.</returns>
    private static ClaimsPrincipal User(Guid? photo, params string[] permissions)
    {
        var identity = new ClaimsIdentity("Jwt");
        identity.AddClaim(new Claim(AppClaimTypes.FullName, "Шевченко Тарас"));
        identity.AddClaim(new Claim(AppClaimTypes.ShortName, "Тарас"));
        if (photo is { } id)
        {
            identity.AddClaim(new Claim(AppClaimTypes.Photo, id.ToString("N")));
        }

        foreach (var permission in permissions)
        {
            identity.AddClaim(new Claim(AppClaimTypes.Permission, permission));
        }

        return new ClaimsPrincipal(identity);
    }

    /// <summary>
    /// Runs the callbacks registered for the start of the response (DefaultHttpContext never starts one itself).
    /// </summary>
    /// <param name="context">The context.</param>
    /// <returns>A task that completes when the callbacks ran.</returns>
    private static Task StartResponse(DefaultHttpContext context)
        => context.Features.Get<IHttpResponseFeature>() is StartableResponse startable
            ? startable.StartAsync()
            : Task.CompletedTask;

    /// <summary>
    /// Reads the response body.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <returns>The body.</returns>
    private static async Task<string> Body(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, leaveOpen: true);
        return await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tells whether a requirement is met by a user.
    /// </summary>
    /// <param name="requirement">The requirement.</param>
    /// <param name="user">The user.</param>
    /// <returns>Whether it succeeded.</returns>
    private static async Task<bool> Allowed(PermissionRequirement requirement, ClaimsPrincipal user)
    {
        var context = new AuthorizationHandlerContext([requirement], user, null);
        await new PermissionAuthorizationHandler().HandleAsync(context);
        return context.HasSucceeded;
    }

    /// <summary>
    /// A response feature that runs the callbacks registered for the start of the response when the test says so.
    /// </summary>
    private sealed class StartableResponse : HttpResponseFeature
    {
        /// <summary>
        /// The callbacks.
        /// </summary>
        private readonly List<(Func<object, Task> Callback, object State)> _starting = [];

        /// <inheritdoc />
        public override void OnStarting(Func<object, Task> callback, object state) => _starting.Add((callback, state));

        /// <summary>
        /// Runs the callbacks.
        /// </summary>
        /// <returns>A task that completes when they ran.</returns>
        public async Task StartAsync()
        {
            foreach (var (callback, state) in _starting)
            {
                await callback(state);
            }
        }
    }
}
