using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Options;
using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Modules.Notifications.Delivery.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Shared.Email;

namespace ODC.Modules.Notifications.UnitTests.Delivery;

/// <summary>
/// The immediate e-mails about notifications: who gets one, what it says, and how many at most.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class ImmediateDeliveryTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_notification_goes_by_e_mail_once_its_delay_is_over()
    {
        using var cabinet = new DeliveryCabinet(database);
        await NotifyAsync(cabinet, Draft(NotificationKind.DocumentToSign));
        Assert.Equal(0, await cabinet.Services().Get<NotificationDeliveries>().RunAsync(Token));

        Assert.Equal(1, await cabinet.DeliverAsync());

        var email = Assert.Single(cabinet.Sent);
        Assert.Equal(cabinet.Person.Email, email.To);
        Assert.Equal(EmailPriority.Notice, email.Priority);
        Assert.Contains("Наказ № 5", email.Subject, StringComparison.Ordinal);
        Assert.Contains("https://odc.test/o/A/documents/5", email.Text, StringComparison.Ordinal);
        Assert.Contains(cabinet.World.A.Name, email.Text, StringComparison.Ordinal);
        Assert.StartsWith("https://odc.test/api/v1/notifications/unsubscribe?token=", email.UnsubscribeUrl, StringComparison.Ordinal);

        // What was written stays in the cabinet.
        Assert.DoesNotContain("Таємний текст", email.Text + email.Html + email.Subject, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_was_read_meanwhile_is_not_e_mailed()
    {
        using var cabinet = new DeliveryCabinet(database);
        var notification = cabinet.Add(NotificationKind.DocumentToSign);
        notification.MarkRead(cabinet.Clock.GetUtcNow());
        await cabinet.World.Db.SaveChangesAsync(Token);

        Assert.Equal(0, await cabinet.DeliverAsync());

        Assert.Empty(cabinet.Sent);
        Assert.Null(await cabinet.StateOfAsync(notification));
    }

    [Fact]
    public async Task An_unproven_address_and_a_blocked_account_get_nothing()
    {
        using var cabinet = new DeliveryCabinet(database);
        cabinet.Add(NotificationKind.DocumentToSign, user: cabinet.World.EmployeeS);
        cabinet.Prove(cabinet.World.StewardA);
        cabinet.World.StewardA.SetActive(false);
        await cabinet.World.Master.SaveChangesAsync(Token);
        cabinet.Add(NotificationKind.DocumentToSign, user: cabinet.World.StewardA);

        Assert.Equal(0, await cabinet.DeliverAsync());

        Assert.Empty(cabinet.Sent);
    }

    [Fact]
    public async Task Whoever_does_not_belong_to_the_organization_any_more_gets_nothing()
    {
        using var cabinet = new DeliveryCabinet(database);
        cabinet.Add(NotificationKind.DocumentToSign);
        await cabinet.World.Db.StaffPositions.Where(p => p.UserId == cabinet.Person.Id).ExecuteDeleteAsync(Token);

        Assert.Equal(0, await cabinet.DeliverAsync());

        Assert.Empty(cabinet.Sent);
    }

    [Fact]
    public async Task Only_what_the_person_wants_at_once_is_planned()
    {
        using var cabinet = new DeliveryCabinet(database);
        await NotifyAsync(cabinet, Draft(NotificationKind.DocumentSigned));
        await NotifyAsync(cabinet, Draft(NotificationKind.ChatMessage));

        // Whoever handles requests gets the e-mail of the requests themselves.
        await NotifyAsync(cabinet, Draft(NotificationKind.TicketCreated));
        Assert.False(await cabinet.World.Db.NotificationDeliveries.AnyAsync(Token));

        await NotifyAsync(cabinet, Draft(NotificationKind.TicketReply));
        Assert.True(await cabinet.World.Db.NotificationDeliveries.AnyAsync(Token));
    }

    [Fact]
    public async Task A_choice_changed_meanwhile_decides()
    {
        using var cabinet = new DeliveryCabinet(database);
        var notification = cabinet.Add(NotificationKind.DocumentToSign);
        await cabinet.ChooseAsync(NotificationCategory.DocumentsAction, DeliveryMode.Off);

        Assert.Equal(0, await cabinet.DeliverAsync());

        Assert.Empty(cabinet.Sent);
        Assert.Null(await cabinet.StateOfAsync(notification));
    }

    [Fact]
    public async Task Messages_collected_in_one_notification_send_one_e_mail()
    {
        using var cabinet = new DeliveryCabinet(database);
        await cabinet.ChooseAsync(NotificationCategory.Chats, DeliveryMode.Immediately);
        var draft = Draft(NotificationKind.ChatMessage) with { Collect = true };
        await NotifyAsync(cabinet, draft);
        Assert.Equal(1, await cabinet.DeliverAsync());

        await NotifyAsync(cabinet, draft);
        await NotifyAsync(cabinet, draft);

        Assert.Equal(0, await cabinet.DeliverAsync());
        Assert.Single(cabinet.Sent);
    }

    [Fact]
    public async Task One_item_sends_one_e_mail_within_its_interval_and_the_rest_waits_for_the_digest()
    {
        using var cabinet = new DeliveryCabinet(database);
        var item = Guid.NewGuid();
        var first = cabinet.Add(NotificationKind.TicketReply, item);
        Assert.Equal(1, await cabinet.DeliverAsync());

        var second = cabinet.Add(NotificationKind.TicketStatusChanged, item);
        var other = cabinet.Add(NotificationKind.TicketReply);
        Assert.Equal(1, await cabinet.DeliverAsync());
        Assert.Equal(DeliveryState.Sent, await cabinet.StateOfAsync(first));
        Assert.Equal(DeliveryState.Deferred, await cabinet.StateOfAsync(second));
        Assert.Equal(DeliveryState.Sent, await cabinet.StateOfAsync(other));

        cabinet.Clock.Advance(cabinet.Limits.ItemInterval);
        cabinet.Add(NotificationKind.TicketReply, item);
        Assert.Equal(1, await cabinet.DeliverAsync());
    }

    [Fact]
    public async Task An_hour_brings_only_so_many_e_mails()
    {
        using var cabinet = new DeliveryCabinet(database) { Limits = new NotificationEmailOptions { MaxPerHour = 2 } };
        var added = new List<Notification>();
        while (added.Count < 3)
        {
            cabinet.Clock.Advance(TimeSpan.FromSeconds(1));
            added.Add(cabinet.Add(NotificationKind.DocumentToSign));
        }

        Assert.Equal(2, await cabinet.DeliverAsync());
        Assert.Equal(DeliveryState.Deferred, await cabinet.StateOfAsync(added[^1]));

        cabinet.Clock.Advance(TimeSpan.FromHours(1));
        cabinet.Add(NotificationKind.DocumentToSign);
        Assert.Equal(1, await cabinet.DeliverAsync());
    }

    [Fact]
    public async Task A_delivery_repeated_after_a_crash_sends_nothing_twice()
    {
        using var cabinet = new DeliveryCabinet(database);
        var notification = cabinet.Add(NotificationKind.DocumentToSign);
        Assert.Equal(1, await cabinet.DeliverAsync());

        // The server stopped after the e-mail was saved and before the organization's row was.
        await cabinet.World.Db.NotificationDeliveries.ExecuteUpdateAsync(static s => s.SetProperty(static d => d.State, DeliveryState.Waiting), Token);
        await cabinet.DeliverAsync();

        Assert.Single(cabinet.Sent);
        Assert.Equal(DeliveryState.Sent, await cabinet.StateOfAsync(notification));
    }

    [Fact]
    public async Task What_waited_longer_than_a_day_goes_into_the_digest()
    {
        using var cabinet = new DeliveryCabinet(database);
        var notification = cabinet.Add(NotificationKind.DocumentToSign);
        cabinet.Clock.Advance(TimeSpan.FromDays(1));

        Assert.Equal(0, await cabinet.DeliverAsync());

        Assert.Equal(DeliveryState.Deferred, await cabinet.StateOfAsync(notification));
    }

    /// <summary>
    /// A notification about a document or another item.
    /// </summary>
    /// <param name="kind">What it tells about.</param>
    /// <returns>The draft.</returns>
    private static NotificationDraft Draft(NotificationKind kind) => new(kind, null, Guid.NewGuid(), "Наказ № 5", "Таємний текст", "/documents/5");

    /// <summary>
    /// Notifies the person as an event handler does.
    /// </summary>
    /// <param name="cabinet">The cabinet.</param>
    /// <param name="draft">The notification.</param>
    /// <returns>Completes when saved.</returns>
    private static Task NotifyAsync(DeliveryCabinet cabinet, NotificationDraft draft)
        => cabinet.Services().Get<INotifier>().NotifyAsync(draft, [cabinet.Person.Id], Token);
}
