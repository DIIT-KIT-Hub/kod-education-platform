using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Endpoints;
using ODC.Modules.Notifications.Notifications.Options;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;

namespace ODC.Modules.Notifications;

/// <summary>
/// The notifications of a person: the reactions to the events of the other modules, the inbox and its live updates, and the retention of old notifications.
/// </summary>
public sealed class NotificationsModule : IModule
{
    /// <inheritdoc />
    public string Name => "Notifications";

    /// <inheritdoc />
    public ModuleData Data { get; } = new(
        [],
        [typeof(Notification)],
        static builder =>
        {
            builder.Properties<NotificationKind>().HaveConversion<string>().HaveMaxLength(32);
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
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
        => endpoints.MapNotifications();
}
