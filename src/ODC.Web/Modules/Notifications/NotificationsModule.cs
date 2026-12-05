namespace ODC.Web.Modules.Notifications;

/// <summary>
/// The notifications of a person: the reactions to the events of the other modules, the inbox and its live updates.
/// </summary>
public sealed class NotificationsModule : IModule
{
    /// <inheritdoc />
    public string Name => "Notifications";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<INotifier, Notifier>();
        services.AddScoped<NotificationInbox>();
    }
}
