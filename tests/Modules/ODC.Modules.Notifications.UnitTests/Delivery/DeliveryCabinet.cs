using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Options;
using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Push.Options;
using ODC.Modules.Notifications.Telegram.Options;
using ODC.Platform.Infrastructure.Gateway;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;

namespace ODC.Modules.Notifications.UnitTests.Delivery;

/// <summary>
/// The cabinet of the delivery tests: two organizations, a clock that stands still at noon in Kyiv, the settings of the
/// e-mails and the audit entries that were added.
/// </summary>
internal sealed class DeliveryCabinet : IDisposable
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DeliveryCabinet"/> class on emptied test databases. The address of
    /// employee A is proven, nobody else's.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public DeliveryCabinet(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        World = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
        Prove(Person);
    }

    /// <summary>
    /// Gets the cabinet with its organizations and people.
    /// </summary>
    public TwoOrganizations World { get; }

    /// <summary>
    /// Gets the clock: 10:00 UTC is 12:00 in Kyiv in December.
    /// </summary>
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// Gets the settings of the e-mails.
    /// </summary>
    public NotificationEmailOptions Limits { get; init; } = new();

    /// <summary>
    /// Gets the settings of the browsers' notifications (off unless a test names a contact).
    /// </summary>
    public PushOptions Push { get; init; } = new();

    /// <summary>
    /// Gets the settings of the bot (off unless a test names one).
    /// </summary>
    public TelegramOptions Telegram { get; init; } = new();

    /// <summary>
    /// Gets the settings of the notification gateway (none unless a test names one).
    /// </summary>
    public GatewayOptions Gateway { get; } = new();

    /// <summary>
    /// Gets the servers outside the cabinet: the push services, Telegram and the gateway.
    /// </summary>
    public OutsideServers Outside { get; } = new();

    /// <summary>
    /// Gets the audit entries that were added.
    /// </summary>
    public RecordedAudit Audit { get; } = new();

    /// <summary>
    /// Gets the keys of the tokens.
    /// </summary>
    public IDataProtectionProvider Keys { get; } = new EphemeralDataProtectionProvider();

    /// <summary>
    /// Gets or sets a value indicating whether the database of the organization does not answer.
    /// </summary>
    public bool IsSilent { get; set; }

    /// <summary>
    /// Gets the person who is told of things.
    /// </summary>
    public User Person => World.EmployeeA;

    /// <summary>
    /// Gets the e-mails that were queued.
    /// </summary>
    public IReadOnlyList<EmailMessage> Sent => World.Emails.Sent;

    public void Dispose()
    {
        Outside.Dispose();
        World.Dispose();
    }

    /// <summary>
    /// The services of a request of the person.
    /// </summary>
    /// <returns>The services.</returns>
    public TwoOrganizations.Services Services() => Services(Person);

    /// <summary>
    /// The services of a request of somebody.
    /// </summary>
    /// <param name="user">Who.</param>
    /// <returns>The services.</returns>
    public TwoOrganizations.Services Services(User user) => World.As(user, services =>
    {
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton(Keys);
        services.AddSingleton<IAuditLogger>(Audit);
        services.AddSingleton(Options.Create(Limits));
        services.AddSingleton(Options.Create(Push));
        services.AddSingleton(Options.Create(Telegram));
        services.AddSingleton(Options.Create(Gateway));
        services.AddSingleton<GatewayClient>();
        services.AddSingleton<IHttpClientFactory>(Outside);
        services.AddSingleton<LogThrottle>();
        services.AddSingleton<IAcrossOrganizations>(provider => new SingleOrganization(provider) { Incomplete = IsSilent });
    });

    /// <summary>
    /// Marks the address of an account proven by its owner.
    /// </summary>
    /// <param name="user">The account.</param>
    public void Prove(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        user.EmailConfirmed = true;
        World.Master.SaveChanges();
    }

    /// <summary>
    /// Sets how the person wants to be told of a category.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <param name="mode">The mode.</param>
    /// <returns>Completes when saved.</returns>
    public async Task ChooseAsync(NotificationCategory category, DeliveryMode mode)
        => await Services().Get<DeliveryPreferenceStore>().ChangeAsync(
            Person.Id,
            current => current with { Email = new Dictionary<NotificationCategory, DeliveryMode>(current.Email) { [category] = mode } },
            static () => { },
            shownRevision: null,
            TestContext.Current.CancellationToken);

    /// <summary>
    /// Adds a notification of now, with a delivery by e-mail unless told otherwise.
    /// </summary>
    /// <param name="kind">What it tells about.</param>
    /// <param name="entityId">The item, or <see langword="null"/> for a new one.</param>
    /// <param name="user">The recipient, or <see langword="null"/> for the person.</param>
    /// <param name="subject">The title of the item.</param>
    /// <param name="delivery">Whether an immediate e-mail was planned.</param>
    /// <returns>The notification.</returns>
    public Notification Add(NotificationKind kind, Guid? entityId = null, User? user = null, string subject = "Наказ № 5", bool delivery = true)
    {
        var notification = new Notification((user ?? Person).Id, kind, World.EmployeeS.Id, entityId ?? Guid.NewGuid(), subject, "Таємний текст", null, "/documents/5", Clock.GetUtcNow());
        World.Db.Add(notification);
        if (delivery)
        {
            World.Db.Add(new NotificationDelivery(notification.Id, NotificationChannel.Email, notification.CreatedAt));
        }

        World.Db.SaveChanges();
        return notification;
    }

    /// <summary>
    /// Adds a notification of now with a delivery through a channel other than e-mail.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="kind">What it tells about.</param>
    /// <param name="entityId">The item, or <see langword="null"/> for a new one.</param>
    /// <param name="subject">The title of the item.</param>
    /// <returns>The notification.</returns>
    public Notification Plan(NotificationChannel channel, NotificationKind kind = NotificationKind.DocumentToSign, Guid? entityId = null, string subject = "Наказ № 5")
    {
        var notification = Add(kind, entityId, subject: subject, delivery: false);
        World.Db.Add(new NotificationDelivery(notification.Id, channel, notification.CreatedAt));
        World.Db.SaveChanges();
        return notification;
    }

    /// <summary>
    /// Delivers what is due after the delay.
    /// </summary>
    /// <returns>How many e-mails were queued.</returns>
    public Task<int> DeliverAsync()
    {
        Clock.Advance(Limits.Delay);
        World.Db.ChangeTracker.Clear();
        return Services().Get<NotificationDeliveries>().RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Sends the due digests.
    /// </summary>
    /// <returns>How many were sent.</returns>
    public Task<int> DigestAsync()
    {
        World.Db.ChangeTracker.Clear();
        return Services().Get<NotificationDigests>().RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// The state of the delivery of a notification.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <returns>The state, or <see langword="null"/> without a delivery.</returns>
    public async Task<DeliveryState?> StateOfAsync(Notification notification)
        => await World.Db.NotificationDeliveries.AsNoTracking()
            .Where(d => d.NotificationId == notification.Id)
            .Select(static d => (DeliveryState?)d.State)
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken);

    /// <summary>
    /// An audit log that remembers what was added.
    /// </summary>
    internal sealed class RecordedAudit : IAuditLogger
    {
        /// <summary>
        /// Gets the actions with the entity and the details.
        /// </summary>
        public List<(string Action, string? EntityId, string? Details)> Entries { get; } = [];

        public void Add(string action, string? entityType = null, string? entityId = null, string? details = null, AuditTrail trail = AuditTrail.Either)
        {
            // Two requests at once share the record.
            lock (Entries)
            {
                Entries.Add((action, entityId, details));
            }
        }

        public void AddFor(string action, Guid userId, string? userName, string? details = null) => Entries.Add((action, userId.ToString(), details));

        public void Discard()
        {
            // The tests save once, so nothing is taken back.
        }

        public Task WriteAsync(string action, Guid? userId, string? userName, string? details, CancellationToken cancellationToken)
        {
            Entries.Add((action, userId?.ToString(), details));
            return Task.CompletedTask;
        }
    }
}
