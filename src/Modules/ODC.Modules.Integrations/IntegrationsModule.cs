using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Modules.Integrations.ApiKeys.Endpoints;
using ODC.Modules.Integrations.ApiKeys.Options;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Modules.Integrations.Mcp.Endpoints;
using ODC.Modules.Integrations.Mcp.Services;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.Endpoints;
using ODC.Modules.Integrations.Webhooks.Options;
using ODC.Modules.Integrations.Webhooks.Services;
using ODC.Platform.Infrastructure.Net;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.Integrations;

/// <summary>
/// The integrations with other systems: the personal API keys (their authentication scheme, their limits and their end), the
/// webhooks of an organization (the subscriptions, the queue of deliveries and its sender) and the reading of documents by
/// AI assistants (the Model Context Protocol over the same keys).
/// </summary>
public sealed class IntegrationsModule : IModule
{
    /// <inheritdoc />
    public string Name => "Integrations";

    /// <inheritdoc />
    public ModuleData Data { get; } = new(
        [typeof(ApiKey)],
        [typeof(WebhookSubscription), typeof(WebhookDelivery)],
        static builder =>
        {
            builder.Properties<ApiKeyEnd>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<WebhookDeliveryStatus>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<WebhookFailure>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<WebhookDisabling>().HaveConversion<string>().HaveMaxLength(32);
        });

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddOptions<IntegrationRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<IntegrationRateLimitOptions>>(static (options, settings) =>
        {
            var limit = settings.Value.IntegrationChanges;
            options.AddPolicy(IntegrationRateLimitPolicies.Changes, context => PersonRateLimits.Within(context, IntegrationRateLimitPolicies.Changes, limit, TimeSpan.FromHours(1)));

            // Per key, not per person: one assistant that runs wild leaves the owner's other programs their share.
            var calls = settings.Value.Mcp;
            options.AddPolicy(IntegrationRateLimitPolicies.Mcp, context => RateLimitPartition.GetFixedWindowLimiter(
                $"{IntegrationRateLimitPolicies.Mcp}:{context.User.ApiKeyId?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)}",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = RateLimitShare.Of(context, calls), Window = TimeSpan.FromMinutes(1) }));
        });
        AddApiKeys(services);
        AddWebhooks(services);
        services.AddScoped<McpTools>();
        services.AddScoped<McpActivity>();
        services.AddScoped<McpServer>();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapApiKeys();
        endpoints.MapWebhooks();
        endpoints.MapMcp();
    }

    /// <summary>
    /// Adds the API keys: the scheme the host hands the requests with a key to, the limits and the end of the keys.
    /// </summary>
    /// <param name="services">The services.</param>
    private static void AddApiKeys(IServiceCollection services)
    {
        services.AddOptions<ApiKeyOptions>().BindConfiguration(ApiKeyOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        if (services.FindProcessRole().ServesRequests)
        {
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyDefaults.AuthenticationScheme, static _ => { });
        }

        services.AddSingleton<ApiKeyLimits>();
        services.AddScoped<ApiKeyEnding>();
        services.AddScoped<ICredentialCopies, ApiKeyCopies>();
        services.AddScoped<ApiKeyLists>();
        services.AddScoped<ApiKeyAdministration>();
        services.AddBackgroundWork<ApiKeyRetentionService>(WorkPlace.Worker);
    }

    /// <summary>
    /// Adds the webhooks: the protected secrets, the client that reaches public addresses alone and the sender.
    /// </summary>
    /// <param name="services">The services.</param>
    private static void AddWebhooks(IServiceCollection services)
    {
        services.AddOptions<WebhookOptions>().BindConfiguration(WebhookOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

        // The address is typed by a person, so the client goes nowhere a server must not go (SSRF): no proxy, no redirect
        // to follow, public addresses alone, checked on the very address connected to.
        services.AddHttpClient(WebhookClient.ClientName, static client => client.Timeout = WebhookClient.Timeout)
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.None,
                ConnectCallback = PublicAddresses.ConnectAsync,
                MaxResponseHeadersLength = 16,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                UseCookies = false,
                UseProxy = false,
            });
        services.AddSingleton<WebhookClient>();
        services.AddSingleton<WebhookSecrets>();
        services.AddSingleton<WebhookSchedule>();
        services.AddScoped<WebhookService>();
        services.AddSingleton<WebhookSender>();
        services.AddBackgroundWork<WebhookDeliveryService>(WorkPlace.Worker);
    }
}
