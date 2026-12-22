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
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Modules;
using ODC.Platform.Security;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Localization;
using ODC.Platform.Shared.Realtime;
using ODC.SharedKernel.Localization;
using ODC.Web.Realtime;
using ODC.Web.Spa;

namespace ODC.Web.Hosting;

/// <summary>
/// Registers the presentation layer: REST API, SignalR, JWT authentication, authorization and security services.
/// </summary>
internal static class WebServiceCollectionExtensions
{
    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the presentation layer services.
        /// </summary>
        /// <param name="configuration">The configuration.</param>
        /// <returns>The service collection.</returns>
        public IServiceCollection AddWebServices(IConfiguration configuration)
        {
            // The REST API: the controllers of the modules. What they read (MVC), what they answer (typed results) and the
            // OpenAPI document follow the same conventions, so the generated client types match the real payloads (enums as
            // names, numbers as numbers).
            services.AddApiControllers(ModuleCatalog.Assemblies);
            services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(static options => ConfigureJson(options.JsonSerializerOptions));
            services.ConfigureHttpJsonOptions(static options => ConfigureJson(options.SerializerOptions));

            // Every problem answer names its request by the trace identifier (32 hexadecimal digits, as the audit entries and
            // the log lines keep it): the person reads it to the support, and it finds the request's every log line and
            // audit entry. Its code goes to the request's log line.
            services.AddProblemDetails(static options => options.CustomizeProblemDetails = static context =>
            {
                context.ProblemDetails.Extensions["traceId"] = OdcTelemetry.CurrentTraceId() ?? context.HttpContext.TraceIdentifier;
                if (context.ProblemDetails.Extensions.TryGetValue("code", out var code) && code is string text)
                {
                    RequestStatistics.Current?.Answered(text);
                }
            });

            // /health/live (the process answers) and /health/ready (the master database, organizations unavailable, the
            // server-side verification of signatures). The signing check keeps its answer, so it is one instance.
            services.AddSingleton<SigningHealthCheck>();
            services.AddHealthChecks()
                .AddCheck<DatabaseHealthCheck>("databases", tags: [DatabaseHealthCheck.ReadyTag])
                .AddCheck<SigningHealthCheck>("signing", tags: [DatabaseHealthCheck.ReadyTag])
                .AddCheck<StorageHealthCheck>("storage", tags: [DatabaseHealthCheck.ReadyTag]);

            services.AddExceptionHandler<ApiExceptionHandler>();
            services.AddOpenApi(static options =>
            {
                options.AddSchemaTransformer<NonNullableEnumSchemaTransformer>();
                options.AddSchemaTransformer<NullableDictionaryValueSchemaTransformer>();
            });

            // Hub messages carry the same DTOs as the REST API: the same JSON conventions.
            services.AddSignalR(static options => options.AddFilter<OrganizationHubFilter>()).AddJsonProtocol(static options => ConfigureJson(options.PayloadSerializerOptions));
            services.AddSingleton<IUserIdProvider, SubjectUserIdProvider>();
            services.AddSingleton<ILiveMessages, LiveMessages>();

            services.AddJwtAuthentication();
            services.AddPermissionAuthorization();
            services.AddRateLimiting(configuration);

            // HSTS outside Development (UseWebPipeline): a year; subdomains and the preload list only when the operator
            // owns the whole domain (Security:Hsts:IncludeSubDomains / Preload).
            services.AddHsts(options =>
            {
                options.MaxAge = TimeSpan.FromDays(365);
                options.IncludeSubDomains = configuration.GetValue("Security:Hsts:IncludeSubDomains", false);
                options.Preload = configuration.GetValue("Security:Hsts:Preload", false);
            });

            // No "Server: Kestrel": the answers do not name the server software.
            services.Configure<KestrelServerOptions>(static options => options.AddServerHeader = false);
            services.AddTrustedProxies(configuration);

            services.AddAntiforgery(static options =>
            {
                options.HeaderName = "X-CSRF-TOKEN";
                options.Cookie.Name = "__Host-odc.af";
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
        /// Configures stateless JWT authentication: <see cref="JwtAuthenticationHandler"/> for signed-in users and
        /// <see cref="TwoFactorJwtHandler"/> for the step between the password and the second factor.
        /// </summary>
        private void AddJwtAuthentication()
        {
            services.AddAuthentication(JwtDefaults.AuthenticationScheme)
                .AddScheme<JwtAuthenticationOptions, JwtAuthenticationHandler>(JwtDefaults.AuthenticationScheme, static _ => { })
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
        /// Adds rate limits: account forms (brute force), the REST API and the people search (the modules add their own
        /// policies: activation, the signing relay); the numbers come from the section <c>RateLimits</c>
        /// (<see cref="RateLimitOptions"/>).
        /// </summary>
        /// <param name="configuration">The configuration.</param>
        private void AddRateLimiting(IConfiguration configuration)
        {
            services.AddOptions<RateLimitOptions>().Bind(configuration.GetSection(RateLimitOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
            services.AddRateLimiter(static _ => { });
            services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>(static (options, settings) =>
            {
                var limits = settings.Value;
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = static (rejected, _) => new ValueTask(TypedResults.Problem(
                    detail: Texts.T("Забагато запитів. Спробуйте трохи пізніше."),
                    statusCode: StatusCodes.Status429TooManyRequests,
                    extensions: new Dictionary<string, object?> { ["code"] = "too_many_requests" }).ExecuteAsync(rejected.HttpContext));
                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                {
                    var client = ClientAddress.Key(context.Connection.RemoteIpAddress);

                    // Requests that verify passwords or codes: the authentication API and the profile security actions.
                    if (HttpMethods.IsPost(context.Request.Method)
                        && (context.Request.Path.StartsWithSegments(ApiRoutes.Root + "/auth", StringComparison.OrdinalIgnoreCase)
                            || context.Request.Path.StartsWithSegments(ApiRoutes.Root + "/profile", StringComparison.OrdinalIgnoreCase)))
                    {
                        return RateLimitPartition.GetFixedWindowLimiter($"account:{client}", _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = limits.Account,
                            Window = TimeSpan.FromMinutes(1),
                        });
                    }

                    if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
                    {
                        var key = context.User.UserId?.ToString() ?? client;
                        return RateLimitPartition.GetTokenBucketLimiter($"api:{key}", _ => new TokenBucketRateLimiterOptions
                        {
                            TokenLimit = limits.Api,
                            TokensPerPeriod = limits.Api,
                            ReplenishmentPeriod = TimeSpan.FromMinutes(1),
                        });
                    }

                    return RateLimitPartition.GetNoLimiter("none");
                });

                // The pickers that find people of other organizations: per person, so nobody walks the addresses.
                options.AddPolicy(RateLimitPolicies.PeopleSearch, context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        $"{RateLimitPolicies.PeopleSearch}:{context.User.UserId?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)}",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.PeopleSearch, Window = TimeSpan.FromMinutes(1) }));
            });
        }
    }

    /// <summary>
    /// Applies the API JSON conventions: enums as their names, numbers only as JSON numbers.
    /// </summary>
    /// <param name="options">The serializer options.</param>
    private static void ConfigureJson(JsonSerializerOptions options)
    {
        options.Converters.Add(new JsonStringEnumConverter());
        options.NumberHandling = JsonNumberHandling.Strict;
    }
}
