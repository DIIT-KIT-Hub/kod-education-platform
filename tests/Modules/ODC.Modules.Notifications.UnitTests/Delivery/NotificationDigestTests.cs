using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Delivery.Options;
using ODC.Modules.Notifications.Delivery.Persistence;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Email;

namespace ODC.Modules.Notifications.UnitTests.Delivery;

/// <summary>
/// The daily digest: when it is sent, to whom, and what it lists.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class NotificationDigestTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_digest_lists_the_unread_of_its_categories_and_what_was_put_off()
    {
        using var cabinet = new DeliveryCabinet(database);
        cabinet.Add(NotificationKind.DocumentSigned, subject: "Підписаний наказ", delivery: false);
        cabinet.Add(NotificationKind.DocumentToSign, subject: "Щойно на підпис");
        cabinet.Add(NotificationKind.ChatMessage, subject: "Розмова", delivery: false);
        var deferred = cabinet.Add(NotificationKind.DocumentToSign, subject: "Відкладений наказ");
        await SetStateAsync(cabinet, deferred, DeliveryState.Deferred);
        var read = cabinet.Add(NotificationKind.DocumentRejected, subject: "Прочитаний наказ", delivery: false);
        read.MarkRead(cabinet.Clock.GetUtcNow());
        await cabinet.World.Db.SaveChangesAsync(Token);

        Assert.Equal(1, await cabinet.DigestAsync());

        var email = Assert.Single(cabinet.Sent);
        Assert.Equal(cabinet.Person.Email, email.To);
        Assert.Equal(EmailPriority.Notice, email.Priority);
        Assert.Contains("Підписаний наказ", email.Text, StringComparison.Ordinal);
        Assert.Contains("Відкладений наказ", email.Text, StringComparison.Ordinal);
        Assert.Contains("https://odc.test/o/A/documents/5", email.Text, StringComparison.Ordinal);
        Assert.Contains(cabinet.World.A.Name, email.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Щойно на підпис", email.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Розмова", email.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Прочитаний наказ", email.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Таємний текст", email.Text + email.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_day_brings_one_digest_and_only_with_something_new()
    {
        using var cabinet = new DeliveryCabinet(database);
        cabinet.Add(NotificationKind.DocumentSigned, subject: "Перший наказ", delivery: false);
        Assert.Equal(1, await cabinet.DigestAsync());

        cabinet.Clock.Advance(TimeSpan.FromHours(1));
        cabinet.Add(NotificationKind.DocumentSigned, subject: "Другий наказ", delivery: false);
        Assert.Equal(0, await cabinet.DigestAsync());

        cabinet.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(1, await cabinet.DigestAsync());
        Assert.Contains("Другий наказ", cabinet.Sent[^1].Text, StringComparison.Ordinal);

        // The day after nothing is new: what is still unread was told of.
        cabinet.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(0, await cabinet.DigestAsync());
        Assert.Equal(2, cabinet.Sent.Count);
    }

    [Fact]
    public async Task A_digest_waits_for_the_hour_of_the_person_in_kyiv()
    {
        using var cabinet = new DeliveryCabinet(database);
        var settings = new NotificationSettings(cabinet.Person.Id);
        settings.Set(true, 13);
        cabinet.World.Master.Add(settings);
        await cabinet.World.Master.SaveChangesAsync(Token);
        cabinet.Add(NotificationKind.DocumentSigned, delivery: false);

        // 12:00 in Kyiv, then 13:00.
        Assert.Equal(0, await cabinet.DigestAsync());
        cabinet.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(1, await cabinet.DigestAsync());
    }

    [Fact]
    public async Task Nobody_unproven_blocked_or_switched_off_gets_a_digest()
    {
        using var cabinet = new DeliveryCabinet(database);
        cabinet.Add(NotificationKind.DocumentSigned, user: cabinet.World.EmployeeS, delivery: false);
        cabinet.Prove(cabinet.World.StewardA);
        cabinet.World.StewardA.SetActive(false);
        var off = new NotificationSettings(cabinet.Person.Id);
        off.Set(false, 9);
        cabinet.World.Master.Add(off);
        await cabinet.World.Master.SaveChangesAsync(Token);
        cabinet.Add(NotificationKind.DocumentSigned, user: cabinet.World.StewardA, delivery: false);
        cabinet.Add(NotificationKind.DocumentSigned, delivery: false);

        Assert.Equal(0, await cabinet.DigestAsync());

        Assert.Empty(cabinet.Sent);
    }

    [Fact]
    public async Task An_account_another_server_claimed_is_left_alone_until_the_claim_runs_out()
    {
        using var cabinet = new DeliveryCabinet(database);
        cabinet.Add(NotificationKind.DocumentSigned, delivery: false);
        var until = cabinet.Clock.GetUtcNow().AddMinutes(5);
        await cabinet.World.Master.Database.ExecuteSqlAsync($"INSERT INTO notification_digests (user_id, claimed_until) VALUES ({cabinet.Person.Id}, {until})", Token);

        Assert.Equal(0, await cabinet.DigestAsync());

        cabinet.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(1, await cabinet.DigestAsync());
        var digest = await cabinet.World.Master.NotificationDigests.AsNoTracking().SingleAsync(d => d.UserId == cabinet.Person.Id, Token);
        Assert.Equal(new DateOnly(2026, 12, 21), digest.LastRunOn);
        Assert.Equal(cabinet.Clock.GetUtcNow(), digest.LastDigestAt);
        Assert.Null(digest.ClaimedUntil);
    }

    [Fact]
    public async Task A_long_digest_lists_the_newest_and_counts_the_rest()
    {
        using var cabinet = new DeliveryCabinet(database) { Limits = new NotificationEmailOptions { DigestLines = 2 } };
        foreach (var number in Enumerable.Range(1, 5))
        {
            cabinet.Clock.Advance(TimeSpan.FromSeconds(1));
            cabinet.Add(NotificationKind.DocumentSigned, subject: $"Документ-{number}", delivery: false);
        }

        Assert.Equal(1, await cabinet.DigestAsync());

        var text = Assert.Single(cabinet.Sent).Text;
        Assert.Contains("Документ-5", text, StringComparison.Ordinal);
        Assert.Contains("Документ-4", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Документ-3", text, StringComparison.Ordinal);
        Assert.Contains("ще 3", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Sets what became of the immediate e-mail of a notification.
    /// </summary>
    /// <param name="cabinet">The cabinet.</param>
    /// <param name="notification">The notification.</param>
    /// <param name="state">The state.</param>
    /// <returns>How many rows changed.</returns>
    private static Task<int> SetStateAsync(DeliveryCabinet cabinet, Notification notification, DeliveryState state)
        => cabinet.World.Db.NotificationDeliveries.Where(d => d.NotificationId == notification.Id).ExecuteUpdateAsync(s => s.SetProperty(static d => d.State, state), Token);
}
