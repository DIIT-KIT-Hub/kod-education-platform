using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Modules;
using ODC.Platform.Security;
using ODC.SharedKernel.Localization;
using ODC.Web.Logging;
using ODC.Web.Realtime;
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
        /// Configures middleware and maps endpoints.
        /// </summary>
        /// <returns>The web application.</returns>
        public WebApplication UseWebPipeline()
        {
            // First: the client address and scheme from trusted reverse proxies (rate limits, audit, session IPs, HTTPS).
            app.UseForwardedHeaders();

            // An organization's addresses (/o/{code}/…) are served as the plain ones with the organization remembered.
            app.UseMiddleware<OrganizationPathMiddleware>();
            app.UseRequestLogging();

            // Failures answer with problem details (RFC 9457); the pages are the static client.
            app.UseExceptionHandler();
            if (!app.Environment.IsDevelopment())
            {
                app.UseHsts();
            }

            app.UseMiddleware<SecurityHeadersMiddleware>();
            app.UseHttpsRedirection();
            app.UseSpaFiles();

            app.UseRouting();
            app.UseAuthentication();

            // After authentication (the language saved in the user's profile is a claim) and before the organization's
            // middleware, so its answers (organization_not_found, no_organization) speak the user's language.
            app.UseRequestLocalization();

            // The limits count by the person (authenticated above) or the address, before any database is read for the
            // organization of the request: a flood stops here (review I6).
            app.UseRateLimiter();

            // After authentication, before authorization: the organization of the request and the permissions there.
            app.UseMiddleware<OrganizationMiddleware>();
            app.UseAuthorization();
            app.UseMiddleware<AccountSetupMiddleware>();

            app.MapStaticAssets().AllowAnonymous();
            app.MapApiEndpoints(ModuleCatalog.Assemblies);

            // SignalR checks the user only when connecting: closing at the token expiry makes the client reconnect with
            // a fresh token, so a blocked user or an ended sign-in stops receiving chat messages.
            app.MapHub<LiveHub>(LiveHub.Route, static options => options.CloseOnAuthenticationExpiration = true);

            // What the modules serve outside the API group (the signing relay, the trust list, images).
            foreach (var module in ModuleCatalog.All)
            {
                module.MapEndpoints(app);
            }

            // For load balancers and supervisors: the status word only (Healthy, Degraded, Unhealthy), no details.
            app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = static _ => false }).AllowAnonymous();
            app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = static check => check.Tags.Contains(DatabaseHealthCheck.ReadyTag) }).AllowAnonymous();
            app.MapSpaFallback();

            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi().AllowAnonymous();
                app.MapScalarApiReference(static options => options.WithTitle(Texts.T("КОД REST API"))).AllowAnonymous();
            }

            return app;
        }
    }
}
