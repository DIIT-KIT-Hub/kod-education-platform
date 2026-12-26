using System.Net.Mime;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Modules;
using ODC.Platform.Security;
using ODC.SharedKernel.Localization;
using ODC.Web.Limits;
using ODC.Web.Logging;
using ODC.Web.Realtime;
using ODC.Web.Reports;
using ODC.Web.Spa;
using Scalar.AspNetCore;

namespace ODC.Web.Hosting;

/// <summary>
/// Configures the HTTP pipeline and endpoints.
/// </summary>
internal static class WebApplicationExtensions
{
    /// <param name="app">The web application.</param>
    extension(WebApplication app)
    {
        /// <summary>
        /// Applies database migrations and seeds the initial data.
        /// </summary>
        /// <returns>A task that completes when the database is ready.</returns>
        public async Task InitializeDatabaseAsync()
        {
            await using var scope = app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(app.Lifetime.ApplicationStopping);
            await app.PrepareLogTableAsync();
        }

        /// <summary>
        /// Configures what the process answers by its role (<c>Hosting:Role</c>).
        /// </summary>
        /// <returns>The web application.</returns>
        public WebApplication UseHostPipeline()
            => app.Services.GetRequiredService<IProcessRole>().ServesRequests ? app.UseWebPipeline() : app.UseWorkerPipeline();

        /// <summary>
        /// Configures a process that only does background work: it answers its health and nothing else.
        /// </summary>
        /// <returns>The web application.</returns>
        public WebApplication UseWorkerPipeline()
        {
            app.MapHealth();
            return app;
        }

        /// <summary>
        /// Configures middleware and maps endpoints.
        /// </summary>
        /// <returns>The web application.</returns>
        public WebApplication UseWebPipeline()
        {
            // First: the client address and scheme from trusted reverse proxies (rate limits, audit, session IPs, HTTPS).
            app.UseForwardedHeaders();
            app.UseMiddleware<UntrustedProxyMiddleware>();

            // An organization's addresses (/o/{code}/…) are served as the plain ones with the organization remembered.
            app.UseMiddleware<OrganizationPathMiddleware>();
            app.UseRequestLogging();

            // Failures answer with problem details (RFC 9457); the pages are the static client.
            app.UseExceptionHandler();
            if (!app.Environment.IsDevelopment())
            {
                app.UseMiddleware<StrictTransportSecurityMiddleware>();
            }

            app.UseMiddleware<SecurityHeadersMiddleware>();
            app.UseHttpsRedirection();
            app.UseSpaFiles();

            // By the address alone, before the sign-in is read and for every path of the site (audit RATE-03); the client's own
            // files, served above, are not counted, so an office behind one address loads the application freely.
            app.UseMiddleware<AddressRateLimitMiddleware>();
            app.UseRouting();

            // Before authentication: a page of another site must not even renew the person's tokens through the hub.
            app.UseMiddleware<HubOriginMiddleware>();
            app.UseAuthentication();

            // After authentication (the language saved in the user's profile is a claim) and before the organization's
            // middleware, so its answers (organization_not_found, no_organization) speak the user's language.
            app.UseRequestLocalization();

            // These limits count by the person (authenticated above) or the address, before any database is read for the
            // organization of the request: a flood stops here (review I6).
            app.UseRateLimiter();

            // After authentication, before authorization: the organization of the request and the permissions there.
            app.UseMiddleware<OrganizationMiddleware>();
            app.UseAuthorization();
            app.UseMiddleware<AccountSetupMiddleware>();
            app.UseMiddleware<LiveConnectionLimitMiddleware>();
            app.UseMiddleware<LiveBackplaneMiddleware>();

            app.MapStaticAssets().AllowAnonymous().WithMetadata(new WithoutSignInAttribute());
            app.MapModules(ModuleCatalog.All);

            // SignalR checks the user only when connecting: closing at the token expiry makes the client reconnect with
            // a fresh token, so a blocked user or an ended sign-in stops receiving chat messages.
            app.MapHub<LiveHub>(LiveHub.Route, static options => options.CloseOnAuthenticationExpiration = true);

            app.MapHealth();
            app.MapCspReports();
            app.MapSpaFallback();

            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi().AllowAnonymous();
                app.MapScalarApiReference(static options => options.WithTitle(Texts.T("КОД REST API"))).AllowAnonymous();
            }

            return app;
        }

        /// <summary>
        /// Maps the health of the process, for load balancers and supervisors: the status word only (Healthy, Degraded,
        /// Unhealthy), no details; their probes stay out of the HTTP metrics. The readiness is kept for some seconds: anybody
        /// may ask it.
        /// </summary>
        private void MapHealth()
        {
            app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = static _ => false }).AllowAnonymous().WithMetadata(new WithoutSignInAttribute()).DisableHttpMetrics();
            app.Map("/health/ready", GetReadinessAsync).AllowAnonymous().WithMetadata(new WithoutSignInAttribute()).DisableHttpMetrics().ExcludeFromDescription();
        }
    }

    /// <summary>
    /// Answers whether the cabinet is ready: the status word, as the health checks' own endpoint writes it.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="readiness">The readiness.</param>
    /// <returns>The word: 200, or 503 when the cabinet is unhealthy.</returns>
    private static async Task<IResult> GetReadinessAsync(HttpContext context, ReadinessReport readiness)
    {
        var status = await readiness.GetAsync(context.RequestAborted);
        context.Response.Headers.CacheControl = "no-store, no-cache";
        return TypedResults.Text(
            status.ToString(),
            MediaTypeNames.Text.Plain,
            statusCode: status == HealthStatus.Unhealthy ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK);
    }
}
