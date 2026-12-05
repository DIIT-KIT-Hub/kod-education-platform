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
using ODC.Web.Endpoints;
using ODC.Web.Features.Auth.Activation;
using ODC.Web.Features.Chats;
using ODC.Web.Features.News.Discussion;
using ODC.Web.Features.Notifications;
using ODC.Web.Features.Signing;
using ODC.Web.Infrastructure.Identity.Authentication;
using ODC.Web.Infrastructure.Identity.Tokens;
using ODC.Web.Infrastructure.Tenancy;
using ODC.Web.Realtime;
using ODC.Web.Security;
using ODC.Web.Shared;
using ODC.Web.Shared.Identity;
using ODC.Web.Shared.Localization;
using ODC.Web.Shared.Signatures;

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
            // The REST API (minimal APIs) and the OpenAPI document share these options, so the generated client types
            // match the real payloads (enums as names, numbers as numbers).
            services.ConfigureHttpJsonOptions(static options => ConfigureJson(options.SerializerOptions));
            services.AddProblemDetails();

            // /health/live (the process answers) and /health/ready (the master database, organizations unavailable).
            services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("databases", tags: [DatabaseHealthCheck.ReadyTag]);

            // Minimal API validation (.NET 10, source generated): the data annotations of request records answer 400.
            services.AddValidation();
            services.AddExceptionHandler<ApiExceptionHandler>();
            services.AddOpenApi(static options => options.AddSchemaTransformer<NonNullableEnumSchemaTransformer>());

            // Hub messages carry the same DTOs as the REST API: the same JSON conventions.
            services.AddSignalR(static options => options.AddFilter<OrganizationHubFilter>()).AddJsonProtocol(static options => ConfigureJson(options.PayloadSerializerOptions));
            services.AddSingleton<IUserIdProvider, SubjectUserIdProvider>();
            services.AddSingleton<INewsDiscussionEvents, LiveNewsDiscussionEvents>();
            services.AddSingleton<IChatEvents, LiveChatEvents>();
            services.AddSingleton<INotificationEvents, LiveNotificationEvents>();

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
            services.Configure<SigningOptions>(configuration.GetSection(SigningOptions.SectionName));
            services.AddHttpClient(EuSignProxyEndpoint.HttpClientName, static (sp, client) =>
                {
                    var seconds = sp.GetRequiredService<IOptions<SigningOptions>>().Value.ProxyTimeoutSeconds;
                    client.Timeout = TimeSpan.FromSeconds(Math.Clamp(seconds, 5, 60));
                })
                .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    AutomaticDecompression = DecompressionMethods.None,
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                    UseCookies = false,
                    UseProxy = false,
                    ConnectCallback = PublicAddresses.ConnectAsync,
                });

            services.AddSingleton<TrustListStore>();
            services.AddSingleton<ICertificateTrust, QualifiedCertificateTrust>();
            services.AddSingleton<IitSignatureVerifier>();
            services.AddSingleton<INationalSignatures>(static provider => provider.GetRequiredService<IitSignatureVerifier>());
            services.AddHostedService<TrustListRefreshService>();
            services.AddHttpClient(TrustListRefreshService.HttpClientName, static client => client.Timeout = TimeSpan.FromMinutes(2))
                .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });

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
        /// <returns>The service collection.</returns>
        private IServiceCollection AddJwtAuthentication()
        {
            services.AddAuthentication(JwtDefaults.AuthenticationScheme)
                .AddScheme<JwtAuthenticationOptions, JwtAuthenticationHandler>(JwtDefaults.AuthenticationScheme, static _ => { })
                .AddScheme<AuthenticationSchemeOptions, TwoFactorJwtHandler>(IdentityConstants.TwoFactorUserIdScheme, static _ => { });

            return services;
        }

        /// <summary>
        /// Accepts <c>X-Forwarded-For</c> / <c>X-Forwarded-Proto</c> only from trusted reverse proxies: loopback and the
        /// addresses in <c>ReverseProxy:KnownProxies</c> / <c>ReverseProxy:KnownNetworks</c> (CIDR). Headers from anyone
        /// else are ignored, so clients cannot spoof their IP to evade rate limits or falsify the audit log.
        /// </summary>
        /// <param name="configuration">The configuration.</param>
        /// <returns>The service collection.</returns>
        private IServiceCollection AddTrustedProxies(IConfiguration configuration)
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

            return services;
        }

        /// <summary>
        /// Adds permission-based authorization; every endpoint requires an authenticated user unless marked anonymous.
        /// </summary>
        /// <returns>The service collection.</returns>
        private IServiceCollection AddPermissionAuthorization()
        {
            services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
            services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
            services.AddAuthorizationBuilder()
                .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

            return services;
        }

        /// <summary>
        /// Adds rate limits: account forms (brute force), the REST API and the signing relay; the numbers come from the
        /// section <c>RateLimits</c> (<see cref="RateLimitOptions"/>).
        /// </summary>
        /// <param name="configuration">The configuration.</param>
        /// <returns>The service collection.</returns>
        private IServiceCollection AddRateLimiting(IConfiguration configuration)
        {
            services.AddOptions<RateLimitOptions>().Bind(configuration.GetSection(RateLimitOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
            services.AddRateLimiter(static _ => { });
            services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>(static (options, settings) =>
            {
                var limits = settings.Value;
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                {
                    var client = ClientAddress.Key(context.Connection.RemoteIpAddress);

                    // Requests that verify passwords or codes: the authentication API and the profile security actions.
                    if (HttpMethods.IsPost(context.Request.Method)
                        && (context.Request.Path.StartsWithSegments("/api/v1/auth", StringComparison.OrdinalIgnoreCase)
                            || context.Request.Path.StartsWithSegments("/api/v1/profile", StringComparison.OrdinalIgnoreCase)))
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

                // Activation codes: per address the database limits them; per client this stops sweeps over many addresses.
                options.AddPolicy(ActivationApi.RateLimitPolicy, context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        $"activation:{ClientAddress.Key(context.Connection.RemoteIpAddress)}",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.Activation, Window = TimeSpan.FromMinutes(10) }));

                // The pickers that find people of other organizations: per person, so nobody walks the addresses.
                options.AddPolicy(ExternalParticipants.SearchLimit, context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        $"people-search:{context.User.UserId?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)}",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.PeopleSearch, Window = TimeSpan.FromMinutes(1) }));

                options.AddPolicy(EuSignProxyEndpoint.RateLimitPolicy, context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        $"eusign:{context.User.UserId?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)}",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.EuSignProxy, Window = TimeSpan.FromMinutes(1) }));
            });

            return services;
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
