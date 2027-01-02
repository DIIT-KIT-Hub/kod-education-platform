using System.Net;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Channels.Core.Telegram;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Endpoints;
using ODC.Modules.Notifications.Delivery.Options;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Endpoints;
using ODC.Modules.Notifications.Notifications.Options;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Modules.Notifications.Push.Domain;
using ODC.Modules.Notifications.Push.Endpoints;
using ODC.Modules.Notifications.Push.Options;
using ODC.Modules.Notifications.Push.Services;
using ODC.Modules.Notifications.Telegram.Domain;
using ODC.Modules.Notifications.Telegram.Endpoints;
using ODC.Modules.Notifications.Telegram.Options;
using ODC.Modules.Notifications.Telegram.Services;
using ODC.Platform.Infrastructure.Gateway;
using ODC.Platform.Infrastructure.Net;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.Notifications;

/// <summary>
/// The notifications of a person: the reactions to the events of the other modules, the inbox and its live updates, the
/// delivery outside the cabinet (e-mail, the browsers, Telegram) as each person wants it, and the retention of old notifications.
/// </summary>
public sealed class NotificationsModule : IModule
{
    /// <inheritdoc />
    public string Name => "Notifications";

    /// <inheritdoc />
    public ModuleData Data { get; } = new(
        [
            typeof(NotificationSettings),
            typeof(NotificationPreference),
            typeof(NotificationDigest),
            typeof(SentNotificationEmail),
            typeof(SentChannelMessage),
            typeof(PushSubscription),
            typeof(TelegramLink),
            typeof(TelegramLinkCode),
            typeof(TelegramBot),
        ],
        [typeof(Notification), typeof(NotificationDelivery)],
        static builder =>
        {
            builder.Properties<NotificationKind>().HaveConversion<string>().HaveMaxLength(32);
            builder.Properties<NotificationCategory>().HaveConversion<string>().HaveMaxLength(24);
            builder.Properties<NotificationChannel>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<DeliveryMode>().HaveConversion<string>().HaveMaxLength(16);
            builder.Properties<DeliveryState>().HaveConversion<string>().HaveMaxLength(16);
        });

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<INotifier, Notifier>();
        services.AddScoped<NotificationInbox>();
        services.AddScoped<NotificationRecipients>();
        services.AddScoped<IParticipationEvidence, NotificationParticipation>();
        services.AddSingleton<INotificationEvents, LiveNotificationEvents>();
        services.AddOptions<NotificationRetentionOptions>().BindConfiguration(NotificationRetentionOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddBackgroundWork<NotificationRetentionService>(WorkPlace.Worker, DuringMaintenance.Pauses);
        AddDelivery(services);
        AddPush(services);
        AddTelegram(services);
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapNotificationDelivery();
        endpoints.MapPushNotifications();
        endpoints.MapTelegramNotifications();
        endpoints.MapNotifications();
    }

    /// <summary>
    /// Registers the delivery outside the cabinet. A further channel is another <see cref="INotificationChannel"/> here.
    /// </summary>
    /// <param name="services">The services.</param>
    private static void AddDelivery(IServiceCollection services)
    {
        services.AddOptions<NotificationEmailOptions>().BindConfiguration(NotificationEmailOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<NotificationRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<NotificationRateLimitOptions>>(static (options, settings) =>
        {
            var limits = settings.Value;
            options.AddPolicy(DeliveryRateLimitPolicies.Settings, context => PersonRateLimits.Within(context, DeliveryRateLimitPolicies.Settings, limits.NotificationSettings, TimeSpan.FromMinutes(1)));
            options.AddPolicy(DeliveryRateLimitPolicies.Unsubscribe, context => PersonRateLimits.Within(context, DeliveryRateLimitPolicies.Unsubscribe, limits.NotificationUnsubscribe, TimeSpan.FromMinutes(1)));
            options.AddPolicy(DeliveryRateLimitPolicies.PushChanges, context => PersonRateLimits.Within(context, DeliveryRateLimitPolicies.PushChanges, limits.NotificationPushChanges, TimeSpan.FromHours(1)));
            options.AddPolicy(DeliveryRateLimitPolicies.PushTests, context => PersonRateLimits.Within(context, DeliveryRateLimitPolicies.PushTests, limits.NotificationPushTests, TimeSpan.FromMinutes(10)));
            options.AddPolicy(DeliveryRateLimitPolicies.TelegramLinks, context => PersonRateLimits.Within(context, DeliveryRateLimitPolicies.TelegramLinks, limits.NotificationTelegramLinks, TimeSpan.FromHours(1)));
        });
        services.AddScoped<INotificationChannel, EmailNotificationChannel>();
        services.AddScoped<DeliveryPreferenceStore>();
        services.AddScoped<DeliveryPlanner>();
        services.AddScoped<DeliveryRecipients>();
        services.AddScoped<NotificationDeliveries>();
        services.AddScoped<ImmediateEmails>();
        services.AddScoped<ChannelMessages>();
        services.AddSingleton<ChannelPauses>();
        services.AddScoped<NotificationDigests>();
        services.AddScoped<IAccountTraces, DeliveryTraces>();
        services.AddSingleton<UnsubscribeTokens>();
        services.AddSingleton<NotificationEmailComposer>();
        services.AddBackgroundWork<NotificationDeliveryService>(WorkPlace.Worker, DuringMaintenance.Pauses);
        services.AddBackgroundWork<NotificationDigestService>(WorkPlace.Worker, DuringMaintenance.Pauses);
    }

    /// <summary>
    /// Adds the notifications of the browsers: the key of the cabinet and the client of the push services.
    /// </summary>
    /// <param name="services">The services.</param>
    private static void AddPush(IServiceCollection services)
    {
        services.AddOptions<PushOptions>().BindConfiguration(PushOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddHttpClient(PushClient.ClientName, static client => client.Timeout = PushClient.Timeout)
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(CreateHandler);
        services.AddSingleton<VapidKeys>();
        services.AddSingleton<PushClient>();
        services.AddScoped<PushMessages>();
        services.AddScoped<INotificationChannel, PushNotificationChannel>();
    }

    /// <summary>
    /// Adds the bot in Telegram: the way to it (this process itself or the notification gateway), the links and the reading of its
    /// commands.
    /// </summary>
    /// <param name="services">The services.</param>
    private static void AddTelegram(IServiceCollection services)
    {
        services.AddOptions<TelegramOptions>().BindConfiguration(TelegramOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<TelegramOptions>, TelegramSettings>();
        services.AddHttpClient(DirectTelegramTransport.ClientName, TelegramApi.Prepare)
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(CreateHandler);
        services.AddSingleton<TelegramReports>();
        services.AddSingleton<BotTokenState>();
        if (services.FindProcessRole().RunsBackgroundWork)
        {
            // Only the process that reads the commands of the bot hears what Telegram says of the token.
            services.AddHealthChecks().AddCheck<BotTokenHealthCheck>("telegram-token", tags: [HealthCheckTags.Ready]);
        }

        services.AddSingleton<DirectTelegramTransport>();
        services.AddSingleton<GatewayTelegramTransport>();
        services.AddSingleton<ITelegramTransport>(static provider => provider.GetRequiredService<IOptions<GatewayOptions>>().Value.IsConfigured
            ? provider.GetRequiredService<GatewayTelegramTransport>()
            : provider.GetRequiredService<DirectTelegramTransport>());
        services.AddSingleton<TelegramReplyLimiter>();
        services.AddSingleton<TelegramPolling>();
        services.AddScoped<TelegramLinks>();
        services.AddScoped<TelegramCommands>();
        services.AddScoped<TelegramMessages>();
        services.AddScoped<INotificationChannel, TelegramNotificationChannel>();
        services.AddBackgroundWork<TelegramPollingService>(WorkPlace.Worker, DuringMaintenance.Pauses);
    }

    /// <summary>
    /// The connections to the servers of the channels: public addresses alone, no proxy and no redirect to follow.
    /// </summary>
    /// <returns>The handler.</returns>
    private static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.None,
        ConnectCallback = PublicAddresses.ConnectAsync,
        MaxResponseHeadersLength = 16,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        UseCookies = false,
        UseProxy = false,
    };
}
