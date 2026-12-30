using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Identity.Authentication;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Modules;
using ODC.Platform.Security;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Localization;
using ODC.Platform.Shared.Realtime;
using ODC.SharedKernel.Localization;
using ODC.Web.BackChannel;
using ODC.Web.Limits;
using ODC.Web.Realtime;
using ODC.Web.Spa;

namespace ODC.Web.Hosting;

/// <summary>
/// Registers the presentation layer: REST API, SignalR, JWT authentication, authorization and security services.
/// </summary>
internal static class WebServiceCollectionExtensions
{
    /// <summary>
    /// The largest body of a request whose endpoint names no limit of its own (audit RATE-12; Kestrel's default is 30 MB, for the
    /// anonymous sign-in too): the longest news article, 200 000 characters as JSON, fits.
    /// </summary>
    public const long MaxRequestSize = 1024 * 1024;

    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the presentation layer services of a process that answers requests. The authentication server has the same ones,
        /// since a request passes the same security there; what it answers differs (<c>UseHostPipeline</c>), and what the
        /// readiness checks (<c>AddReadiness</c>).
        /// </summary>
        /// <param name="configuration">The configuration.</param>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddWebServices(IConfiguration configuration)
        {
            // The REST API: the endpoints of the modules. What they read, what they answer and the OpenAPI document follow the
            // same conventions, so the generated client types match the real payloads (enums as names, numbers as numbers). A
            // request that cannot be read is an exception in every environment, so its answer is ours (ApiExceptionHandler).
            services.Configure<RouteHandlerOptions>(static options => options.ThrowOnBadRequest = true);
            services.ConfigureHttpJsonOptions(static options => ConfigureJson(options.SerializerOptions));

            // Every problem answer names its request by the trace identifier (32 hexadecimal digits, as the audit entries and
            // the log lines keep it): the person reads it to the support, and it finds the request's every log line and
            // audit entry. Its code goes to the request's log line, and a 429 or 503 tells when to try again (Retry-After).
            services.AddProblemDetails(static options => options.CustomizeProblemDetails = static context =>
            {
                RetryAfter.Apply(context.HttpContext.Response, context.ProblemDetails.Status, context.ProblemDetails.Extensions);
                context.ProblemDetails.Extensions["traceId"] = OdcTelemetry.CurrentTraceId() ?? context.HttpContext.TraceIdentifier;
                if (context.ProblemDetails.Extensions.TryGetValue("code", out var code) && code is string text)
                {
                    RequestStatistics.Current?.Answered(text);
                }
            });

            services.AddReadiness();
            services.AddExceptionHandler<ApiExceptionHandler>();
            services.AddOpenApi(static options =>
            {
                options.AddSchemaTransformer<NonNullableEnumSchemaTransformer>();
                options.AddSchemaTransformer<NullableDictionaryValueSchemaTransformer>();
                options.AddOperationTransformer<AnyMediaTypeOperationTransformer>();
            });

            // Hub messages carry the same DTOs as the REST API: the same JSON conventions.
            services.AddSignalR(static options => options.AddFilter<OrganizationHubFilter>()).AddJsonProtocol(static options => ConfigureJson(options.PayloadSerializerOptions)).AddBackplane(configuration);
            services.AddSingleton<LiveConnections>();
            services.AddSingleton<ILiveSignIns>(static sp => sp.GetRequiredService<LiveConnections>());
            services.AddBackgroundWork<LiveSignInCheckService>(WorkPlace.Web, DuringMaintenance.Continues);
            services.AddSingleton<TypingSignals>();
            services.AddSingleton<IUserIdProvider, SubjectUserIdProvider>();
            services.AddSingleton<ILiveMessages, LiveMessages>();

            services.AddReportDesk();

            services.AddJwtAuthentication();
            services.AddPermissionAuthorization();
            services.AddRateLimiting(configuration);

            // HSTS outside Development (StrictTransportSecurityMiddleware): a year, with the subdomains of the cabinet's own
            // host (Security:Hsts:IncludeSubDomains); the preload list only when the operator owns the whole domain (Preload).
            services.AddHsts(options =>
            {
                options.MaxAge = TimeSpan.FromDays(365);
                options.IncludeSubDomains = configuration.GetValue("Security:Hsts:IncludeSubDomains", true);
                options.Preload = configuration.GetValue("Security:Hsts:Preload", false);
            });

            // No "Server: Kestrel": the answers do not name the server software. A request is small unless its endpoint says
            // otherwise (LimitRequestSize: the uploads, the signing relay, a confirmation with a signature).
            services.Configure<KestrelServerOptions>(static options =>
            {
                options.AddServerHeader = false;
                options.Limits.MaxRequestBodySize = MaxRequestSize;
            });
            services.AddTrustedProxies(configuration);

            services.AddAntiforgery(static options =>
            {
                options.HeaderName = "X-CSRF-TOKEN";
                options.Cookie.Name = "__Host-Http-odc.af";

                // Without it the path is the request's PathBase, /o/{code} at an organization's address, and a browser throws
                // away a __Host- cookie of any path but "/" (review PIPE-01): nobody could sign in there.
                options.Cookie.Path = "/";
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Strict;
            });

            services.AddScoped<CurrentUser>();
            services.AddScoped<ICurrentUser>(static sp => sp.GetRequiredService<CurrentUser>());

            services.Configure<SpaOptions>(configuration.GetSection(SpaOptions.SectionName));
            services.AddRequestLocalization(static options =>
            {
                var cultures = Languages.All.Select(Languages.CultureOf).ToArray();
                options.SetDefaultCulture(Languages.CultureOf(Languages.Ukrainian));
                options.AddSupportedCultures(cultures);
                options.AddSupportedUICultures(cultures);
                options.RequestCultureProviders = [new LanguageCultureProvider()];
            });

            return services;
        }

        /// <summary>
        /// Adds what <c>/health/ready</c> checks (<c>/health/live</c> only tells that the process answers): the master database
        /// with the organizations unavailable, the backups, and by the role the room for files with the scanner of the uploads,
        /// the key that signs the tokens or, where another process signs them, that process. A module adds its own checks,
        /// tagged <see cref="HealthCheckTags.Ready"/>.
        /// </summary>
        private void AddReadiness()
        {
            var role = services.FindProcessRole();
            services.AddSingleton<ReadinessReport>();
            var checks = services.AddHealthChecks()
                .AddCheck<DatabaseHealthCheck>("databases", tags: [HealthCheckTags.Ready])
                .AddCheck<BackupHealthCheck>("backups", tags: [HealthCheckTags.Ready]);
            if (role.ServesRequests)
            {
                checks
                    .AddCheck<StorageHealthCheck>("storage", tags: [HealthCheckTags.Ready])
                    .AddCheck<AntivirusHealthCheck>("antivirus", tags: [HealthCheckTags.Ready]);
            }

            if (role.IssuesTokens)
            {
                services.AddSingleton<JwtKeyHealthCheck>();
                checks.AddCheck<JwtKeyHealthCheck>("jwt-key", tags: [HealthCheckTags.Ready]);
            }
            else
            {
                checks.AddCheck<AuthServerHealthCheck>("auth-server", tags: [HealthCheckTags.Ready]);
            }
        }

        /// <summary>
        /// Configures stateless JWT authentication: <see cref="JwtAuthenticationHandler"/> for signed-in users and
        /// <see cref="TwoFactorJwtHandler"/> for the step between the password and the second factor. A request that presents
        /// an API key is handed to the key's scheme, which the module Integrations registers, and one of the signing without
        /// an account to that of the module Documents (whatever key it presents: no key opens those addresses). An address of
        /// SCIM, or a request that presents a connection's token anywhere, goes to the scheme of the connections.
        /// </summary>
        private void AddJwtAuthentication()
        {
            static string? Forward(HttpContext context)
            {
                if (ExternalSignerDefaults.IsFor(context))
                {
                    return ExternalSignerDefaults.AuthenticationScheme;
                }

                if (ScimDefaults.IsFor(context) || ScimDefaults.IsPresented(context.Request))
                {
                    return ScimDefaults.AuthenticationScheme;
                }

                return ApiKeyDefaults.IsPresented(context.Request) ? ApiKeyDefaults.AuthenticationScheme : null;
            }

            services.AddAuthentication(JwtDefaults.AuthenticationScheme)
                .AddScheme<JwtAuthenticationOptions, JwtAuthenticationHandler>(JwtDefaults.AuthenticationScheme, static options =>
                    options.ForwardDefaultSelector = Forward)
                .AddScheme<AuthenticationSchemeOptions, TwoFactorJwtHandler>(IdentityConstants.TwoFactorUserIdScheme, static _ => { });
        }

        /// <summary>
        /// Accepts <c>X-Forwarded-For</c> / <c>X-Forwarded-Proto</c> only from trusted reverse proxies: loopback and the
        /// addresses in <c>ReverseProxy:KnownProxies</c> / <c>ReverseProxy:KnownNetworks</c> (CIDR). Headers from anyone
        /// else are ignored, so clients cannot spoof their IP to evade rate limits or falsify the audit log.
        /// </summary>
        /// <param name="configuration">The configuration.</param>
        private void AddTrustedProxies(IConfiguration configuration)
        {
            var proxies = configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [];
            var networks = configuration.GetSection("ReverseProxy:KnownNetworks").Get<string[]>() ?? [];
            services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.ForwardLimit = 1;
                foreach (var proxy in proxies)
                {
                    options.KnownProxies.Add(IPAddress.Parse(proxy));
                }

                foreach (var network in networks)
                {
                    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
                }
            });
        }

        /// <summary>
        /// Adds permission-based authorization; every endpoint requires an authenticated user unless marked anonymous.
        /// </summary>
        private void AddPermissionAuthorization()
        {
            services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
            services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
            services.AddAuthorizationBuilder()
                .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        }

        /// <summary>
        /// Adds rate limits: the client addresses before the sign-in (<see cref="AddressRateLimiter"/>), the general limits of
        /// the REST API after it (<see cref="GeneralRateLimits"/>) and the policies of the host — the people search and the
        /// expensive reads; the modules add their own (activation, the signing relay). The numbers come from the section
        /// <c>RateLimits</c> (<see cref="RateLimitOptions"/>, and the modules' own options of the same section); they are the
        /// cabinet's, and this server enforces its share of those over time (<see cref="RateLimitShare"/>).
        /// </summary>
        /// <param name="configuration">The configuration.</param>
        private void AddRateLimiting(IConfiguration configuration)
        {
            services.AddOptions<RateLimitOptions>()
                .Bind(configuration.GetSection(RateLimitOptions.SectionName))
                .PostConfigure<IOptions<OrganizationOptions>, IProcessRole>(static (limits, organizations, role) => limits.ShareAmong(organizations.Value.Peers(role)))
                .ValidateDataAnnotations()
                .ValidateOnStart();
            services.AddSingleton<AddressRateLimiter>();
            services.AddRateLimiter(static _ => { });
            services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>(static (options, settings) =>
            {
                var limits = settings.Value;
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = static (rejected, _) => new ValueTask(TooManyRequests.WriteAsync(rejected.HttpContext, rejected.Lease));
                options.GlobalLimiter = GeneralRateLimits.Create(limits);

                // The pickers that find people of other organizations: per person, so nobody walks the addresses.
                options.AddPolicy(RateLimitPolicies.PeopleSearch, context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        $"{RateLimitPolicies.PeopleSearch}:{context.User.UserId?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)}",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.PeopleSearch, Window = TimeSpan.FromMinutes(1) }));

                // The reads that cost the most: the exports of people, the audit log, the search by a taxpayer number.
                options.AddPolicy(RateLimitPolicies.ExpensiveReads, context =>
                    GeneralRateLimits.Bucket(context.User.UserId?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress), limits.ExpensiveReads));
            });
        }
    }

    /// <summary>
    /// Applies the API JSON conventions: enums as their names, numbers only as JSON numbers, a property at most once (audit
    /// WEB-09: something in front of the cabinet may read the first of two, the cabinet read the last). An unknown property is
    /// ignored: a page opened before an upgrade may still send one the new version dropped.
    /// </summary>
    /// <param name="options">The serializer options.</param>
    internal static void ConfigureJson(JsonSerializerOptions options)
    {
        options.Converters.Add(new JsonStringEnumConverter());
        options.NumberHandling = JsonNumberHandling.Strict;
        options.AllowDuplicateProperties = false;
    }
}
