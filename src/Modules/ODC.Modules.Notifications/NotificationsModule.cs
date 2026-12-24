using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Endpoints;
using ODC.Modules.Notifications.Delivery.Options;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Endpoints;
using ODC.Modules.Notifications.Notifications.Options;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Modules.Notifications;

/// <summary>
/// The notifications of a person: the reactions to the events of the other modules, the inbox and its live updates, the
/// delivery outside the cabinet (e-mail) as each person wants it, and the retention of old notifications.
/// </summary>
public sealed class NotificationsModule : IModule
{
    /// <inheritdoc />
    public string Name => "Notifications";

    /// <inheritdoc />
    public ModuleData Data { get; } = new(
        [typeof(NotificationSettings), typeof(NotificationPreference), typeof(NotificationDigest), typeof(SentNotificationEmail)],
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
        services.AddHostedService<NotificationRetentionService>();
        AddDelivery(services);
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapNotificationDelivery();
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
        });
        services.AddScoped<INotificationChannel, EmailNotificationChannel>();
        services.AddScoped<DeliveryPreferenceStore>();
        services.AddScoped<DeliveryPlanner>();
        services.AddScoped<DeliveryRecipients>();
        services.AddScoped<NotificationDeliveries>();
        services.AddScoped<ImmediateEmails>();
        services.AddScoped<NotificationDigests>();
        services.AddScoped<IAccountTraces, DeliveryTraces>();
        services.AddSingleton<UnsubscribeTokens>();
        services.AddSingleton<NotificationEmailComposer>();
        services.AddHostedService<NotificationDeliveryService>();
        services.AddHostedService<NotificationDigestService>();
    }
}
