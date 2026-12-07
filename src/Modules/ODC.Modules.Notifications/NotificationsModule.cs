using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Modules;

namespace ODC.Modules.Notifications;

/// <summary>
/// The notifications of a person: the reactions to the events of the other modules, the inbox and its live updates.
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
    }
}
