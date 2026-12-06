using ODC.Modules.Communication.Chats.Commands.PostChatMessage;
using ODC.Modules.Communication.News.Discussion.Commands.CommentOnNews;
using ODC.Modules.Notifications.Notifications.Commands.DeleteNotification;
using ODC.Modules.Notifications.Notifications.Commands.DeleteReadNotifications;
using ODC.Modules.Notifications.Notifications.Commands.MarkAllNotificationsRead;
using ODC.Modules.Notifications.Notifications.Commands.MarkNotificationRead;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;
using ODC.Modules.Notifications.Notifications.Queries.ListNotifications;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Outbox;
using ODC.SharedKernel.Results;

namespace ODC.UnitTests.Modules.Notifications;

/// <summary>
/// Notifications: replies in news, collected chat messages, reading and privacy.
/// </summary>
public sealed class NotificationTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public NotificationTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_reply_reaches_the_author_of_the_comment_but_not_its_own_writer()
    {
        var article = _world.News("Загальна новина", null);
        var root = (await _world.As(_world.EmployeeA).SendAsync(new CommentOnNewsCommand(article.Id, null, "Питання"))).Ok();

        await _world.As(_world.EmployeeA).SendAsync(new CommentOnNewsCommand(article.Id, root, "Доповнення"));
        Assert.Empty(_world.NotificationEvents.Received);

        var reply = (await _world.As(_world.EmployeeB).SendAsync(new CommentOnNewsCommand(article.Id, root, "Відповідь"))).Ok();

        var told = Assert.Single(_world.NotificationEvents.Received);
        Assert.Equal(_world.EmployeeA.Id, told.UserId);
        Assert.Equal(NotificationKind.NewsReply, told.Notification.Kind);
        Assert.Equal(_world.EmployeeB.Id, told.Notification.Actor?.Id);
        Assert.EndsWith($"#comment-{reply}", told.Notification.Link, StringComparison.Ordinal);
        Assert.Equal(1, await _world.As(_world.EmployeeA).SendAsync(new CountUnreadNotificationsQuery()));
    }

    [Fact]
    public async Task Messages_of_a_chat_collect_in_one_notification_until_the_chat_is_read()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        await a.SendAsync(chat, Text("Перше"), CancellationToken.None);
        var second = (await a.SendAsync(chat, Text("Друге"), CancellationToken.None)).Ok();

        var b = _world.As(_world.EmployeeB);
        var collected = Assert.Single((await b.SendAsync(new ListNotificationsQuery())).Items);
        Assert.Equal(2, collected.Count);
        Assert.Equal("Друге", collected.Preview);
        Assert.DoesNotContain(_world.NotificationEvents.Received, r => r.UserId == _world.EmployeeA.Id);

        await b.Chats.MarkReadAsync(chat, second.Sequence, CancellationToken.None);
        Assert.Equal(0, await b.SendAsync(new CountUnreadNotificationsQuery()));

        await a.SendAsync(chat, Text("Третє"), CancellationToken.None);
        Assert.Equal(2, (await b.SendAsync(new ListNotificationsQuery())).TotalCount);
        Assert.Equal(1, await b.SendAsync(new CountUnreadNotificationsQuery()));
    }

    [Fact]
    public async Task Notifications_are_read_and_deleted_only_by_their_recipient()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        await a.SendAsync(chat, Text("Привіт"), CancellationToken.None);
        var b = _world.As(_world.EmployeeB);
        var id = Assert.Single((await b.SendAsync(new ListNotificationsQuery { UnreadOnly = true })).Items).Id;

        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeA).SendAsync(new MarkNotificationReadCommand(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeA).SendAsync(new DeleteNotificationCommand(id))).Failure());

        await b.SendAsync(new MarkAllNotificationsReadCommand());
        Assert.Empty((await b.SendAsync(new ListNotificationsQuery { UnreadOnly = true })).Items);
        Assert.Contains(_world.NotificationEvents.Changed, c => c.UserId == _world.EmployeeB.Id && c.UnreadCount == 0);

        await b.SendAsync(new DeleteReadNotificationsCommand());
        Assert.Equal(0, (await b.SendAsync(new ListNotificationsQuery())).TotalCount);
    }

    [Fact]
    public async Task A_second_delivery_of_one_message_notifies_nobody_twice_and_a_new_message_does()
    {
        var reader = _world.As(_world.EmployeeB);
        var context = _world.As(_world.EmployeeA);
        var notifier = context.Get<INotifier>();
        var delivered = context.Get<DeliveredMessage>();
        var chat = Guid.NewGuid();
        var draft = new NotificationDraft(NotificationKind.ChatMessage, _world.EmployeeA.Id, chat, "Чат", "Привіт", "/chats") { Collect = true };

        // The first delivery saved the notification but lost its inbox row: the message comes again.
        delivered.Id = Guid.NewGuid();
        await notifier.NotifyAsync(draft, [_world.EmployeeB.Id], TestContext.Current.CancellationToken);
        await notifier.NotifyAsync(draft, [_world.EmployeeB.Id], TestContext.Current.CancellationToken);

        var once = Assert.Single((await reader.SendAsync(new ListNotificationsQuery())).Items);
        Assert.Equal(1, once.Count);

        // The next message of the chat is collected into it.
        delivered.Id = Guid.NewGuid();
        await notifier.NotifyAsync(draft, [_world.EmployeeB.Id], TestContext.Current.CancellationToken);
        Assert.Equal(2, Assert.Single((await reader.SendAsync(new ListNotificationsQuery())).Items).Count);
    }

    /// <summary>
    /// Builds a text message.
    /// </summary>
    /// <param name="body">The HTML.</param>
    /// <returns>The message.</returns>
    private static SendChatMessage Text(string body) => new(Guid.NewGuid(), body, []);
}
