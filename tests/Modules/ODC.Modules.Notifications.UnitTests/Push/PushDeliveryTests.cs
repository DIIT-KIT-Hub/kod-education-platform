using System.Buffers.Text;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Push.Commands.RemovePushDevice;
using ODC.Modules.Notifications.Push.Commands.RemovePushEndpoint;
using ODC.Modules.Notifications.Push.Commands.SubscribeToPush;
using ODC.Modules.Notifications.Push.Commands.TestPush;
using ODC.Modules.Notifications.Push.Domain;
using ODC.Modules.Notifications.Push.Dtos;
using ODC.Modules.Notifications.Push.Options;
using ODC.Modules.Notifications.Push.Persistence;
using ODC.Modules.Notifications.Push.Queries.GetPushSettings;
using ODC.Modules.Notifications.Push.Services;
using ODC.Modules.Notifications.UnitTests.Delivery;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.UnitTests.Push;

/// <summary>
/// The browsers of a person: turning the notifications on and off, what is sent and what the answers of a push service do.
/// </summary>
public sealed class PushDeliveryTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with the notifications of the browsers configured.
    /// </summary>
    private readonly DeliveryCabinet _cabinet;

    /// <summary>
    /// The browser of the person.
    /// </summary>
    private readonly SoftwareBrowser _browser = new("https://fcm.googleapis.com/fcm/send/first");

    /// <summary>
    /// Initializes a new instance of the <see cref="PushDeliveryTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public PushDeliveryTests(PostgresDatabase database)
        => _cabinet = new DeliveryCabinet(database) { Push = new PushOptions { Subject = "https://odc.example.com/contacts" } };

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        _browser.Dispose();
        _cabinet.Dispose();
    }

    [Fact]
    public async Task A_notification_reaches_the_browser_encrypted_and_says_what_an_e_mail_would()
    {
        await SubscribeAsync(_browser);
        var notification = _cabinet.Plan(NotificationChannel.Push);

        Assert.Equal(1, await _cabinet.DeliverAsync());

        var call = Assert.Single(_cabinet.Outside.Calls);
        Assert.Equal(_browser.Subscription.Endpoint, call.Address.AbsoluteUri);
        Assert.Equal(("86400", "normal", 32), (call.Headers["TTL"], call.Headers["Urgency"], call.Headers["Topic"].Length));
        var key = (await _cabinet.Services().SendAsync(new GetPushSettingsQuery())).Ok().PublicKey;
        Assert.StartsWith("vapid t=", call.Headers["Authorization"], StringComparison.Ordinal);
        Assert.EndsWith($"k={key}", call.Headers["Authorization"], StringComparison.Ordinal);

        var text = _browser.Read(call.Body);
        var message = JsonElement.Parse(text);
        Assert.Equal("Наказ № 5", message.GetProperty("body").GetString());
        Assert.Equal("/o/A/documents/5", message.GetProperty("url").GetString());
        Assert.Equal(notification.Id.ToString("N"), message.GetProperty("tag").GetString());
        Assert.DoesNotContain("Таємний", text, StringComparison.Ordinal);
        Assert.NotNull((await _cabinet.World.Master.PushSubscriptions.AsNoTracking().SingleAsync(Token)).LastSuccessAt);
    }

    [Fact]
    public async Task A_chat_message_names_nobody()
    {
        await SubscribeAsync(_browser);
        await ChooseChatsAsync();
        _cabinet.Plan(NotificationChannel.Push, NotificationKind.ChatMessage, subject: "Коваль Олена");

        Assert.Equal(1, await _cabinet.DeliverAsync());

        Assert.DoesNotContain("Коваль", _browser.Read(Assert.Single(_cabinet.Outside.Calls).Body), StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_was_read_or_is_told_of_never_is_not_sent()
    {
        await SubscribeAsync(_browser);
        var read = _cabinet.Plan(NotificationChannel.Push);
        read.MarkRead(_cabinet.Clock.GetUtcNow());
        await _cabinet.World.Db.SaveChangesAsync(Token);
        _cabinet.Plan(NotificationChannel.Push, NotificationKind.DocumentSigned);

        Assert.Equal(0, await _cabinet.DeliverAsync());

        Assert.Empty(_cabinet.Outside.Calls);
    }

    [Fact]
    public async Task One_item_is_told_of_once_in_a_while()
    {
        await SubscribeAsync(_browser);
        var document = Guid.NewGuid();
        _cabinet.Plan(NotificationChannel.Push, entityId: document);
        _cabinet.Plan(NotificationChannel.Push, entityId: document);
        _cabinet.Plan(NotificationChannel.Push);

        await _cabinet.DeliverAsync();

        Assert.Equal(2, _cabinet.Outside.Calls.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task A_browser_that_is_gone_is_forgotten(HttpStatusCode status)
    {
        await SubscribeAsync(_browser);
        _cabinet.Outside.Answer = _ => (status, string.Empty);
        _cabinet.Plan(NotificationChannel.Push);

        Assert.Equal(0, await _cabinet.DeliverAsync());

        Assert.False(await _cabinet.World.Master.PushSubscriptions.AnyAsync(Token));
        Assert.Equal(AuditActions.PushUnsubscribed, _cabinet.Audit.Entries[^1].Action);
        Assert.False(await _cabinet.World.Master.SentChannelMessages.AnyAsync(Token));
    }

    [Fact]
    public async Task A_failure_nobody_foresaw_leaves_the_notification_to_be_sent_again()
    {
        // Review R4-E06: the record made before the sending stayed, and the next attempt took the message for sent.
        await SubscribeAsync(_browser);
        _cabinet.Outside.Answer = static _ => throw new InvalidOperationException("Not one of the expected failures.");
        var notification = _cabinet.Plan(NotificationChannel.Push);
        Assert.Equal(0, await _cabinet.DeliverAsync());
        Assert.Equal(DeliveryState.Waiting, await _cabinet.StateOfAsync(notification));

        _cabinet.Outside.Answer = static _ => (HttpStatusCode.Created, string.Empty);
        _cabinet.Clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Equal(1, await _cabinet.DeliverAsync());

        Assert.Equal(2, _cabinet.Outside.Calls.Count);
    }

    [Fact]
    public async Task A_push_service_that_is_down_is_tried_again_and_twenty_failures_in_a_row_end_the_subscription()
    {
        await SubscribeAsync(_browser);
        _cabinet.Outside.AreDown = true;
        var notification = _cabinet.Plan(NotificationChannel.Push);
        Assert.Equal(0, await _cabinet.DeliverAsync());
        Assert.Equal(DeliveryState.Waiting, await _cabinet.StateOfAsync(notification));
        Assert.Equal(1, await FailuresAsync());

        // It answers again: the same notification gets through and the count begins anew.
        _cabinet.Outside.AreDown = false;
        _cabinet.Clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Equal(1, await _cabinet.DeliverAsync());
        Assert.Equal(0, await FailuresAsync());

        _cabinet.Outside.Answer = static _ => (HttpStatusCode.Forbidden, string.Empty);
        for (var attempt = 1; attempt < PushSubscription.MaxFailures; attempt++)
        {
            await TestAsync();
            await TestAsync();
            Assert.Equal(attempt, await FailuresAsync());
            _cabinet.Clock.Advance(TimeSpan.FromHours(1));
        }

        await TestAsync();
        Assert.False(await _cabinet.World.Master.PushSubscriptions.AnyAsync(Token));
    }

    [Fact]
    public async Task The_list_shows_neither_addresses_nor_keys_and_the_key_of_the_cabinet_stays()
    {
        await SubscribeAsync(_browser);
        var settings = (await _cabinet.Services().SendAsync(new GetPushSettingsQuery())).Ok();

        var device = Assert.Single(settings.Devices);
        Assert.Equal(PushAddress.FingerprintOf(_browser.Subscription.Endpoint), device.Fingerprint);
        Assert.DoesNotContain("fcm.googleapis.com", JsonSerializer.Serialize(settings), StringComparison.Ordinal);
        Assert.Equal(settings.PublicKey, (await _cabinet.Services().SendAsync(new GetPushSettingsQuery())).Ok().PublicKey);
        Assert.Single(_cabinet.Audit.Entries, static e => e.Action == AuditActions.PushKeyCreated);
        var secret = await _cabinet.World.Master.PlatformSecrets.AsNoTracking().SingleAsync(static s => s.Name == VapidKeys.SecretName, Token);
        Assert.Equal(settings.PublicKey, new VapidKey(_cabinet.Keys.CreateProtector(VapidKeys.Purpose).Unprotect(Base64Url.DecodeFromChars(secret.Value))).PublicKey);
    }

    [Fact]
    public async Task A_subscription_of_an_unknown_service_or_with_false_keys_is_refused()
    {
        var subscription = _browser.Subscription;
        Assert.Equal(PushErrors.ServiceCode, (await SendAsync(subscription with { Endpoint = "https://localhost/push" })).Error?.Code);
        Assert.Equal(PushErrors.KeysCode, (await SendAsync(subscription with { P256dh = subscription.Auth })).Error?.Code);

        using var off = new SoftwareBrowser("https://fcm.googleapis.com/fcm/send/off");
        _cabinet.Push.Subject = null;
        Assert.Equal(PushErrors.UnavailableCode, (await SendAsync(off.Subscription)).Error?.Code);
        Assert.Null((await _cabinet.Services().SendAsync(new GetPushSettingsQuery())).Ok().PublicKey);
        Assert.False(await _cabinet.World.Master.PushSubscriptions.AnyAsync(Token));
    }

    [Fact]
    public async Task A_person_has_ten_browsers_at_most_and_the_same_one_counts_once()
    {
        for (var number = 0; number < SubscribeToPushHandler.MaxPerPerson; number++)
        {
            using var browser = new SoftwareBrowser($"https://fcm.googleapis.com/fcm/send/{number}");
            await SubscribeAsync(browser);
            await SubscribeAsync(browser);
        }

        Assert.Equal(PushErrors.LimitCode, (await SendAsync(_browser.Subscription)).Error?.Code);
        Assert.Equal(SubscribeToPushHandler.MaxPerPerson, await _cabinet.World.Master.PushSubscriptions.CountAsync(Token));
    }

    [Fact]
    public async Task A_browser_belongs_to_whoever_turned_the_notifications_on_last()
    {
        await SubscribeAsync(_browser);
        var other = _cabinet.World.HrA;
        Assert.True((await _cabinet.Services(other).SendAsync(new SubscribeToPushCommand(_browser.Subscription))).IsSuccess);

        var row = await _cabinet.World.Master.PushSubscriptions.AsNoTracking().SingleAsync(Token);
        Assert.Equal(other.Id, row.UserId);
    }

    [Fact]
    public async Task Nobody_turns_off_another_persons_browser()
    {
        await SubscribeAsync(_browser);
        var id = await _cabinet.World.Master.PushSubscriptions.Select(static s => s.Id).SingleAsync(Token);
        var other = _cabinet.World.HrA;

        Assert.Equal(ErrorType.NotFound, (await _cabinet.Services(other).SendAsync(new RemovePushDeviceCommand(id))).Failure());
        Assert.True((await _cabinet.Services(other).SendAsync(new RemovePushEndpointCommand(new PushRemovalRequestDto(_browser.Subscription.Endpoint)))).IsSuccess);
        Assert.Empty((await _cabinet.Services(other).SendAsync(new GetPushSettingsQuery())).Ok().Devices);
        Assert.True(await _cabinet.World.Master.PushSubscriptions.AnyAsync(Token));

        Assert.True((await _cabinet.Services().SendAsync(new RemovePushDeviceCommand(id))).IsSuccess);
        Assert.False(await _cabinet.World.Master.PushSubscriptions.AnyAsync(Token));
    }

    [Fact]
    public async Task A_sign_out_removes_the_browser_by_its_address()
    {
        await SubscribeAsync(_browser);
        var removal = new RemovePushEndpointCommand(new PushRemovalRequestDto(_browser.Subscription.Endpoint));

        Assert.True((await _cabinet.Services().SendAsync(removal)).IsSuccess);
        Assert.True((await _cabinet.Services().SendAsync(removal)).IsSuccess);

        Assert.False(await _cabinet.World.Master.PushSubscriptions.AnyAsync(Token));
        Assert.Single(_cabinet.Audit.Entries, static e => e.Action == AuditActions.PushUnsubscribed);
    }

    /// <summary>
    /// Turns the notifications on in a browser of the person.
    /// </summary>
    /// <param name="browser">The browser.</param>
    /// <returns>A task.</returns>
    private async Task SubscribeAsync(SoftwareBrowser browser) => Assert.True((await SendAsync(browser.Subscription)).IsSuccess);

    /// <summary>
    /// Sends a subscription of the person.
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <returns>The answer.</returns>
    private Task<Result> SendAsync(PushSubscriptionRequestDto subscription) => _cabinet.Services().SendAsync(new SubscribeToPushCommand(subscription));

    /// <summary>
    /// Sends a test notification.
    /// </summary>
    /// <returns>What became of it.</returns>
    private async Task<PushTestResultDto> TestAsync() => (await _cabinet.Services().SendAsync(new TestPushCommand())).Ok();

    /// <summary>
    /// Has the browsers tell of the chats.
    /// </summary>
    /// <returns>A task.</returns>
    private async Task ChooseChatsAsync()
    {
        var row = new NotificationPreference(_cabinet.Person.Id, NotificationCategory.Chats, DeliveryMode.Off);
        row.SetPush(DeliveryMode.Immediately);
        _cabinet.World.Master.Add(row);
        await _cabinet.World.Master.SaveChangesAsync(Token);
    }

    /// <summary>
    /// The failures in a row of the only browser.
    /// </summary>
    /// <returns>The number.</returns>
    private Task<int> FailuresAsync() => _cabinet.World.Master.PushSubscriptions.AsNoTracking().Select(static s => s.Failures).SingleAsync(Token);
}
