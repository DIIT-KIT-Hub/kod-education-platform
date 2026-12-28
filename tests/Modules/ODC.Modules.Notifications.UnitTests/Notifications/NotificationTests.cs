using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Communication.Chats.Commands.PostChatMessage;
using ODC.Modules.Communication.Contracts.Events;
using ODC.Modules.Communication.News.Commands.DeleteNewsArticle;
using ODC.Modules.Communication.News.Discussion.Commands.CommentOnNews;
using ODC.Modules.Communication.News.Discussion.Commands.DeleteNewsComment;
using ODC.Modules.Communication.News.Discussion.Commands.EditNewsComment;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Discussion.Queries.GetNewsDiscussion;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Modules.Notifications.Delivery.Domain;
using ODC.Modules.Notifications.Notifications.Commands.DeleteNotification;
using ODC.Modules.Notifications.Notifications.Commands.DeleteReadNotifications;
using ODC.Modules.Notifications.Notifications.Commands.MarkAllNotificationsRead;
using ODC.Modules.Notifications.Notifications.Commands.MarkNotificationRead;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.EventHandlers;
using ODC.Modules.Notifications.Notifications.Options;
using ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;
using ODC.Modules.Notifications.Notifications.Queries.ListNotifications;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Notifications.UnitTests.Notifications;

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
    /// The test databases of the class.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public NotificationTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _database = database;
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_reply_reaches_the_author_of_the_comment_but_not_its_own_writer()
    {
        var article = _world.News("Загальна новина");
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
    public async Task Opening_the_discussion_reads_the_notifications_about_its_article()
    {
        var article = _world.News("Новина");
        var author = _world.As(_world.EmployeeA);
        var root = (await author.SendAsync(new CommentOnNewsCommand(article.Id, null, "Питання"))).Ok();
        (await _world.As(_world.EmployeeB).SendAsync(new CommentOnNewsCommand(article.Id, root, "Відповідь"))).Ok();
        Assert.Equal(1, await author.SendAsync(new CountUnreadNotificationsQuery()));

        (await author.SendAsync(new GetNewsDiscussionQuery(article.Id, 1, 10, CommentSort.Oldest))).Ok();

        Assert.Equal(0, await author.SendAsync(new CountUnreadNotificationsQuery()));
    }

    [Fact]
    public async Task A_deleted_article_takes_the_notifications_about_it_with_it()
    {
        var article = _world.News("Новина");
        var kept = _world.News("Інша новина");
        foreach (var id in new[] { article.Id, kept.Id })
        {
            var root = (await _world.As(_world.EmployeeA).SendAsync(new CommentOnNewsCommand(id, null, "Питання"))).Ok();
            (await _world.As(_world.StewardA).SendAsync(new CommentOnNewsCommand(id, root, "Відповідь"))).Ok();
        }

        Assert.Equal(2, await _world.As(_world.EmployeeA).SendAsync(new CountUnreadNotificationsQuery()));

        Assert.True((await _world.As(_world.StewardA).SendAsync(new DeleteNewsArticleCommand(article.Id))).IsSuccess);

        var left = Assert.Single((await _world.As(_world.EmployeeA).SendAsync(new ListNotificationsQuery())).Items);
        Assert.Contains(kept.Slug, left.Link, StringComparison.Ordinal);
        Assert.Contains(_world.NotificationEvents.Changed, c => c.UserId == _world.EmployeeA.Id && c.UnreadCount == 1);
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
    public async Task A_deleted_message_or_comment_takes_its_quotation_out_of_the_notifications()
    {
        // Audit OBJ-07: the preview kept the text of a message its author had deleted for everyone.
        var a = _world.As(_world.EmployeeA);
        var chat = (await a.Chats.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        (await a.Chats.SendAsync(chat, Text("Перше"), CancellationToken.None)).Ok();
        var secret = (await a.Chats.SendAsync(chat, Text("Пароль 12345"), CancellationToken.None)).Ok();
        var article = _world.News("Новина");
        var root = (await _world.As(_world.EmployeeB).SendAsync(new CommentOnNewsCommand(article.Id, null, "Питання"))).Ok();
        var reply = (await a.SendAsync(new CommentOnNewsCommand(article.Id, root, "Помилкова відповідь"))).Ok();
        var before = (await _world.As(_world.EmployeeB).SendAsync(new ListNotificationsQuery())).Items;
        Assert.Equal(2, before.Count);
        Assert.Contains(before, static n => n.Preview == "Пароль 12345");
        Assert.Contains(before, static n => n.Preview == "Помилкова відповідь");

        Assert.True((await a.Chats.DeleteAsync(chat, secret.Id, CancellationToken.None)).IsSuccess);
        Assert.True((await a.SendAsync(new DeleteNewsCommentCommand(article.Id, reply))).IsSuccess);

        // The notifications stay (something did happen), without the text.
        var after = (await _world.As(_world.EmployeeB).SendAsync(new ListNotificationsQuery())).Items;
        Assert.Equal(2, after.Count);
        Assert.All(after, static n => Assert.Null(n.Preview));
        Assert.Contains(_world.NotificationEvents.Changed, c => c.UserId == _world.EmployeeB.Id);
    }

    [Fact]
    public async Task An_edited_message_or_comment_is_quoted_as_it_is_now()
    {
        // Review R4-C03: the preview kept what the author had taken out of the text.
        var a = _world.As(_world.EmployeeA);
        var chat = (await a.Chats.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var secret = (await a.Chats.SendAsync(chat, Text("Пароль 12345"), CancellationToken.None)).Ok();
        var article = _world.News("Новина");
        var root = (await _world.As(_world.EmployeeB).SendAsync(new CommentOnNewsCommand(article.Id, null, "Питання"))).Ok();
        var reply = (await a.SendAsync(new CommentOnNewsCommand(article.Id, root, "Помилкова відповідь"))).Ok();

        Assert.True((await a.Chats.EditAsync(chat, secret.Id, "Пароль надішлю окремо", CancellationToken.None)).IsSuccess);
        Assert.True((await a.SendAsync(new EditNewsCommentCommand(article.Id, reply, "Правильна відповідь"))).IsSuccess);

        var after = (await _world.As(_world.EmployeeB).SendAsync(new ListNotificationsQuery())).Items;
        Assert.Equal(["Пароль надішлю окремо", "Правильна відповідь"], after.Select(static n => n.Preview!).Order(StringComparer.Ordinal));
        Assert.All(after, static n => Assert.Equal(1, n.Count));
        Assert.Contains(_world.NotificationEvents.Changed, c => c.UserId == _world.EmployeeB.Id);

        // A second delivery finds nothing to change and tells nobody.
        var told = _world.NotificationEvents.Changed.Count;
        await a.Get<INotifier>().RequoteAsync(secret.Id, " Пароль надішлю окремо ", [_world.EmployeeB.Id], TestContext.Current.CancellationToken);
        await a.Get<INotifier>().RequoteAsync(secret.Id, " Пароль надішлю окремо ", null, TestContext.Current.CancellationToken);
        Assert.Equal(told, _world.NotificationEvents.Changed.Count);
    }

    [Fact]
    public async Task Someone_taken_out_of_a_chat_does_not_read_what_is_written_into_it_later()
    {
        // Review R4-D01: an edit brought its new text to everybody who had been told of the message, members or not.
        var owner = _world.As(_world.EmployeeA).Chats;
        var chat = (await owner.CreateGroupAsync("Проєкт", [_world.EmployeeB.Id, _world.EmployeeS.Id], CancellationToken.None)).Ok();
        var message = (await owner.SendAsync(chat, Text("Зустріч о десятій"), CancellationToken.None)).Ok();
        Assert.Contains((await _world.As(_world.EmployeeB).SendAsync(new ListNotificationsQuery())).Items, static n => n.Preview == "Зустріч о десятій");

        Assert.True((await owner.RemoveMemberAsync(chat, _world.EmployeeB.Id, CancellationToken.None)).IsSuccess);
        Assert.True((await owner.EditAsync(chat, message.Id, "Код дверей 4417", CancellationToken.None)).IsSuccess);

        Assert.Contains((await _world.As(_world.EmployeeS).SendAsync(new ListNotificationsQuery())).Items, static n => n.Preview == "Код дверей 4417");
        Assert.DoesNotContain((await _world.As(_world.EmployeeB).SendAsync(new ListNotificationsQuery())).Items, static n => n.Preview == "Код дверей 4417");

        // What they were told of stays (something did happen), without a text that is the message's no more.
        Assert.All((await _world.As(_world.EmployeeB).SendAsync(new ListNotificationsQuery())).Items, static n => Assert.Null(n.Preview));

        // A second delivery of the edit changes nothing and tells nobody.
        var told = _world.NotificationEvents.Changed.Count;
        var reaction = _world.As(_world.EmployeeA).Get<IEnumerable<IDomainEventHandler<ChatMessageEdited>>>().OfType<ChatNotifications>().Single();
        await reaction.HandleAsync(new ChatMessageEdited(chat, message.Id), TestContext.Current.CancellationToken);
        Assert.Equal(told, _world.NotificationEvents.Changed.Count);
    }

    [Fact]
    public async Task An_edit_of_a_message_of_another_chat_or_of_one_that_is_gone_quotes_nothing()
    {
        // The readers are those of the chat the event names: a message that is not of it, or is gone, has none.
        var a = _world.As(_world.EmployeeA);
        var chat = (await a.Chats.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var message = (await a.Chats.SendAsync(chat, Text("Пароль 12345"), CancellationToken.None)).Ok();
        var reaction = a.Get<IEnumerable<IDomainEventHandler<ChatMessageEdited>>>().OfType<ChatNotifications>().Single();

        await reaction.HandleAsync(new ChatMessageEdited(Guid.NewGuid(), message.Id), TestContext.Current.CancellationToken);

        Assert.Null(Assert.Single((await _world.As(_world.EmployeeB).SendAsync(new ListNotificationsQuery())).Items).Preview);
    }

    [Fact]
    public async Task An_older_message_edited_leaves_the_quotation_of_the_newest_one()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var first = (await a.SendAsync(chat, Text("Перше"), CancellationToken.None)).Ok();
        (await a.SendAsync(chat, Text("Друге"), CancellationToken.None)).Ok();

        Assert.True((await a.EditAsync(chat, first.Id, "Інше", CancellationToken.None)).IsSuccess);

        Assert.Equal("Друге", Assert.Single((await _world.As(_world.EmployeeB).SendAsync(new ListNotificationsQuery())).Items).Preview);
    }

    [Fact]
    public async Task A_signer_taken_off_the_route_keeps_no_word_of_the_document()
    {
        var context = _world.As(_world.EmployeeA);
        var document = Guid.NewGuid();
        await context.Get<INotifier>().NotifyAsync(
            new NotificationDraft(NotificationKind.DocumentToSign, _world.EmployeeA.Id, document, "Наказ", "Премія Іваненку", "/documents"),
            [_world.EmployeeB.Id, _world.EmployeeS.Id],
            TestContext.Current.CancellationToken);

        await new DeletedContent(context.Get<INotifier>()).HandleAsync(new ItemWithheld(document, [_world.EmployeeB.Id]), TestContext.Current.CancellationToken);

        Assert.Null(Assert.Single((await _world.As(_world.EmployeeB).SendAsync(new ListNotificationsQuery())).Items).Preview);
        Assert.Equal("Премія Іваненку", Assert.Single((await _world.As(_world.EmployeeS).SendAsync(new ListNotificationsQuery())).Items).Preview);
    }

    [Fact]
    public async Task An_older_message_deleted_leaves_the_quotation_of_the_newest_one()
    {
        var a = _world.As(_world.EmployeeA).Chats;
        var chat = (await a.OpenDirectAsync(_world.EmployeeB.Id, CancellationToken.None)).Ok();
        var first = (await a.SendAsync(chat, Text("Перше"), CancellationToken.None)).Ok();
        (await a.SendAsync(chat, Text("Друге"), CancellationToken.None)).Ok();

        Assert.True((await a.DeleteAsync(chat, first.Id, CancellationToken.None)).IsSuccess);

        Assert.Equal("Друге", Assert.Single((await _world.As(_world.EmployeeB).SendAsync(new ListNotificationsQuery())).Items).Preview);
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

    [Fact]
    public async Task Only_members_and_admitted_guests_hear_of_the_organization_and_anybody_of_the_platform_and_its_news()
    {
        var former = _world.AddPerson("former@odc.local");
        var guest = _world.AddPerson("guest@odc.local");
        var known = _world.AddPerson("known@odc.local");
        _world.Master.Participations.Add(new Participation(guest.Id, _world.A.Id, DateTimeOffset.UtcNow, admitted: true));
        _world.Master.Participations.Add(new Participation(known.Id, _world.A.Id, DateTimeOffset.UtcNow, admitted: false));
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var context = _world.As(_world.EmployeeA);
        Guid[] everyone = [_world.EmployeeS.Id, former.Id, guest.Id, known.Id];

        async Task<Guid[]> ToldOfAsync(NotificationKind kind)
        {
            _world.NotificationEvents.Received.Clear();
            context.Get<DeliveredMessage>().Id = Guid.NewGuid();
            await context.Get<INotifier>().NotifyAsync(new NotificationDraft(kind, _world.EmployeeA.Id, Guid.NewGuid(), "Тема", null, "/x"), everyone, TestContext.Current.CancellationToken);
            return [.. _world.NotificationEvents.Received.Select(static r => r.UserId).Order()];
        }

        Assert.Equal(new[] { _world.EmployeeS.Id, guest.Id }.Order(), await ToldOfAsync(NotificationKind.DocumentToSign));
        Assert.Equal(new[] { _world.EmployeeS.Id, guest.Id }.Order(), await ToldOfAsync(NotificationKind.ChatMessage));
        Assert.Equal(everyone.Order(), await ToldOfAsync(NotificationKind.NewsReply));
        Assert.Equal(everyone.Order(), await ToldOfAsync(NotificationKind.TicketReply));
    }

    [Fact]
    public async Task Two_deliveries_of_one_message_at_the_same_moment_leave_one_notification()
    {
        var origin = Guid.NewGuid();
        var draft = new NotificationDraft(NotificationKind.DocumentToSign, _world.EmployeeA.Id, Guid.NewGuid(), "Наказ", null, "/documents");

        // Two servers, each with databases of its own, deliver the same outbox message.
        await using var firstMaster = new MasterDbContext(_database.MasterOptions);
        await using var firstDb = new OrganizationDbContext(_database.OrganizationOptions);
        await using var secondMaster = new MasterDbContext(_database.MasterOptions);
        await using var secondDb = new OrganizationDbContext(_database.OrganizationOptions);
        var first = Server(firstMaster, firstDb);
        var second = Server(secondMaster, secondDb);

        await Task.WhenAll(
            Task.Run(() => first.NotifyAsync(draft, [_world.EmployeeB.Id, _world.EmployeeS.Id], TestContext.Current.CancellationToken), TestContext.Current.CancellationToken),
            Task.Run(() => second.NotifyAsync(draft, [_world.EmployeeB.Id, _world.EmployeeS.Id], TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));

        Assert.Equal(1, (await _world.As(_world.EmployeeB).SendAsync(new ListNotificationsQuery())).TotalCount);
        Assert.Equal(1, (await _world.As(_world.EmployeeS).SendAsync(new ListNotificationsQuery())).TotalCount);

        INotifier Server(MasterDbContext master, OrganizationDbContext db)
        {
            var server = _world.As(_world.EmployeeA, services =>
            {
                services.AddSingleton(master);
                services.AddSingleton(db);
            });
            server.Get<DeliveredMessage>().Id = origin;
            return server.Get<INotifier>();
        }
    }

    [Fact]
    public async Task Old_rows_are_deleted_batch_by_batch_and_only_the_chosen_ones()
    {
        var now = new DateTimeOffset(2026, 12, 8, 3, 0, 0, TimeSpan.Zero);
        for (var day = 1; day <= 5; day++)
        {
            _world.Db.Add(new Notification(_world.EmployeeA.Id, NotificationKind.DocumentToSign, _world.EmployeeB.Id, Guid.NewGuid(), "Наказ", null, null, "/documents", now.AddDays(-day)));
        }

        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using var db = new OrganizationDbContext(_database.OrganizationOptions);
        var before = now.AddDays(-1);
        Assert.Equal(4, await db.Set<Notification>().Where(n => n.CreatedAt < before).OrderBy(static n => n.CreatedAt).ExecuteDeleteInBatchesAsync(2, TestContext.Current.CancellationToken));
        Assert.Equal(before, await db.Set<Notification>().Select(static n => n.CreatedAt).SingleAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Read_notifications_go_after_their_retention_and_unread_ones_after_the_longer_one()
    {
        var now = new DateTimeOffset(2026, 12, 8, 3, 0, 0, TimeSpan.Zero);
        var retention = new NotificationRetentionOptions { ReadDays = 30, UnreadDays = 90 };
        var readLongAgo = Add(now.AddDays(-100), now.AddDays(-31));
        var readRecently = Add(now.AddDays(-100), now.AddDays(-29));
        var unreadOld = Add(now.AddDays(-91), null);
        var unreadYoung = Add(now.AddDays(-89), null);
        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using var db = new OrganizationDbContext(_database.OrganizationOptions);
        Assert.Equal(2, await NotificationRetentionService.PruneAsync(db, retention, now, TestContext.Current.CancellationToken));
        var left = await db.Set<Notification>().Select(n => n.Id).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new[] { readRecently, unreadYoung }.Order(), left.Order());
        Assert.DoesNotContain(readLongAgo, left);
        Assert.DoesNotContain(unreadOld, left);

        Assert.Equal(0, await NotificationRetentionService.PruneAsync(db, new NotificationRetentionOptions { ReadDays = 0, UnreadDays = 0 }, now.AddYears(10), TestContext.Current.CancellationToken));
        Assert.Equal(2, await db.Set<Notification>().CountAsync(TestContext.Current.CancellationToken));

        Assert.Empty(Invalid(new NotificationRetentionOptions()));
        Assert.Empty(Invalid(new NotificationRetentionOptions { ReadDays = 0, UnreadDays = 0 }));
        Assert.Empty(Invalid(new NotificationRetentionOptions { ReadDays = 30, UnreadDays = 0 }));
        Assert.NotEmpty(Invalid(new NotificationRetentionOptions { ReadDays = 90, UnreadDays = 30 }));
        Assert.NotEmpty(Invalid(new NotificationRetentionOptions { ReadDays = 0, UnreadDays = 30 }));
        Assert.NotEmpty(Invalid(new NotificationRetentionOptions { ReadDays = -1 }));

        Guid Add(DateTimeOffset created, DateTimeOffset? read)
        {
            var notification = new Notification(_world.EmployeeA.Id, NotificationKind.DocumentToSign, _world.EmployeeB.Id, Guid.NewGuid(), "Наказ", null, null, "/documents", created);
            if (read is { } moment)
            {
                notification.MarkRead(moment);
            }

            _world.Db.Add(notification);
            return notification.Id;
        }

        static List<System.ComponentModel.DataAnnotations.ValidationResult> Invalid(NotificationRetentionOptions options)
        {
            var results = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
            System.ComponentModel.DataAnnotations.Validator.TryValidateObject(options, new System.ComponentModel.DataAnnotations.ValidationContext(options), results, validateAllProperties: true);
            return results;
        }
    }

    [Fact]
    public async Task The_retention_deletes_old_notifications_as_soon_as_the_server_starts()
    {
        // Review R4-Q07: the first round ran only after six hours, so a server restarted more often deleted nothing. The
        // clock stands still here: only a round at the start can delete the notification.
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var old = new Notification(_world.EmployeeA.Id, NotificationKind.DocumentToSign, _world.EmployeeB.Id, Guid.NewGuid(), "Наказ", null, null, "/documents", clock.GetUtcNow().AddDays(-300));
        old.MarkRead(clock.GetUtcNow().AddDays(-200));
        _world.Db.Add(old);
        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var services = _world.As(_world.EmployeeA);
        using var maintenance = new MaintenanceState(services.Get<IServiceScopeFactory>(), clock, NullLogger<MaintenanceState>.Instance);
        using var service = new NotificationRetentionService(
            services.Get<OrganizationRegistry>(),
            services.Get<OrganizationScopes>(),
            Options.Create(new NotificationRetentionOptions()),
            new MaintenancePause(maintenance, Options.Create(new MaintenanceOptions()), clock),
            clock,
            NullLogger<NotificationRetentionService>.Instance);
        await service.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            await Eventually.UntilAsync(
                async () =>
                {
                    await using var db = new OrganizationDbContext(_database.OrganizationOptions);
                    return !await db.Set<Notification>().AnyAsync(n => n.Id == old.Id, TestContext.Current.CancellationToken);
                },
                TimeSpan.FromSeconds(30),
                "the retention's round at the start");
        }
        finally
        {
            await service.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_departure_takes_what_the_person_was_told_until_then_and_nothing_else()
    {
        // Security test S7-02: a former member let in again as a guest read the titles and the quotations of their time as a
        // member.
        var departure = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var person = await FormerMemberAsync("former.member@example.com", departure);
        var unread = Tell(person.Id, departure.AddDays(-3));
        var read = Tell(person.Id, departure.AddDays(-2), isRead: true);
        var last = Tell(person.Id, departure);
        var since = Tell(person.Id, departure.AddMinutes(1));
        var colleague = Tell(_world.EmployeeB.Id, departure.AddDays(-3));

        // Their own request to the support is no work of the organization: what they were told about it stays.
        var request = new Notification(person.Id, NotificationKind.TicketReply, _world.Admin.Id, Guid.NewGuid(), "Не відкривається сторінка", null, null, "/requests", departure.AddDays(-3));
        request.MarkRead(departure.AddDays(-2));
        _world.Db.Add(request);
        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await DepartAsync(person.Id);

        Assert.Equal(new[] { since, colleague, request.Id }.Order(), await KeptAsync());

        // What was still to go outside the cabinet went with them, and the open pages were told the new count once.
        await using (var db = new OrganizationDbContext(_database.OrganizationOptions))
        {
            var planned = await db.Set<NotificationDelivery>().Select(static d => d.NotificationId).ToListAsync(TestContext.Current.CancellationToken);
            Assert.Equal(new[] { since, colleague }.Order(), planned.Order());
            Assert.DoesNotContain(planned, id => id == unread || id == read || id == last);
        }

        Assert.Equal((person.Id, 1), Assert.Single(_world.NotificationEvents.Changed));

        // The outbox may deliver the departure again.
        await DepartAsync(person.Id);
        Assert.Equal(new[] { since, colleague, request.Id }.Order(), await KeptAsync());
        Assert.Single(_world.NotificationEvents.Changed);
    }

    [Fact]
    public async Task A_departure_delivered_after_the_person_came_back_takes_no_notification()
    {
        var departure = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        var person = await FormerMemberAsync("came.back@example.com", departure, isBack: true);
        var before = Tell(person.Id, departure.AddDays(-1));
        var after = Tell(person.Id, departure.AddDays(1));
        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await DepartAsync(person.Id);

        Assert.Equal(new[] { before, after }.Order(), await KeptAsync());
        Assert.Empty(_world.NotificationEvents.Changed);
    }

    /// <summary>
    /// Builds a text message.
    /// </summary>
    /// <param name="body">The HTML.</param>
    /// <returns>The message.</returns>
    private static SendChatMessage Text(string body) => new(Guid.NewGuid(), body, []);

    /// <summary>
    /// Adds a person who worked in organization A and left it.
    /// </summary>
    /// <param name="email">Their address.</param>
    /// <param name="departure">When they left.</param>
    /// <param name="isBack">Whether they hold a position there again.</param>
    /// <returns>The person.</returns>
    private async Task<User> FormerMemberAsync(string email, DateTimeOffset departure, bool isBack = false)
    {
        var person = _world.AddPerson(email, (_world.AHr, _world.Employee, true));
        (await _world.Db.Members.SingleAsync(m => m.Id == person.Id, TestContext.Current.CancellationToken)).Leave(departure);
        if (!isBack)
        {
            _world.Db.StaffPositions.RemoveRange(_world.PositionsOf(person));
        }

        await _world.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return person;
    }

    /// <summary>
    /// Adds a notification with an e-mail planned for it, unsaved.
    /// </summary>
    /// <param name="recipient">The recipient.</param>
    /// <param name="created">When it was created.</param>
    /// <param name="isRead">Whether it was read.</param>
    /// <returns>Its identifier.</returns>
    private Guid Tell(Guid recipient, DateTimeOffset created, bool isRead = false)
    {
        var notification = new Notification(recipient, NotificationKind.DocumentToSign, _world.EmployeeA.Id, Guid.NewGuid(), "Наказ про премію", null, null, "/documents", created);
        if (isRead)
        {
            notification.MarkRead(created);
        }

        _world.Db.Add(notification);
        _world.Db.Add(new NotificationDelivery(notification.Id, NotificationChannel.Email, created));
        return notification.Id;
    }

    /// <summary>
    /// Delivers the departure of a person to the reaction the module registers.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <returns>A task.</returns>
    private Task DepartAsync(Guid person)
    {
        var reaction = _world.As(_world.Admin).Get<IEnumerable<IDomainEventHandler<LeftOrganization>>>().OfType<NotificationOffboarding>().Single();
        return reaction.HandleAsync(new LeftOrganization(person), TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Reads the notifications the database keeps.
    /// </summary>
    /// <returns>Their identifiers, in order.</returns>
    private async Task<IEnumerable<Guid>> KeptAsync()
    {
        await using var db = new OrganizationDbContext(_database.OrganizationOptions);
        return (await db.Set<Notification>().Select(static n => n.Id).ToListAsync(TestContext.Current.CancellationToken)).Order();
    }
}
