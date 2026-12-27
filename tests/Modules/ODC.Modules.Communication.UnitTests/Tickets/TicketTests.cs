using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Tickets.Commands.AssignTicket;
using ODC.Modules.Communication.Tickets.Commands.ChangeTicketStatus;
using ODC.Modules.Communication.Tickets.Commands.ClassifyTicket;
using ODC.Modules.Communication.Tickets.Commands.CommentOnTicket;
using ODC.Modules.Communication.Tickets.Commands.SubmitTicket;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Modules.Communication.Tickets.Queries.DownloadTicketAttachment;
using ODC.Modules.Communication.Tickets.Queries.GetTicket;
using ODC.Modules.Communication.Tickets.Queries.GetTicketHistory;
using ODC.Modules.Communication.Tickets.Queries.ListTickets;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.UnitTests.Tickets;

/// <summary>
/// Requests: who sees them, the flow of states, the notifications of the people concerned and the attachments.
/// </summary>
public sealed class TicketTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B; HelpDeskB and Admin handle requests.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public TicketTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_request_is_seen_only_by_its_author_and_the_handlers()
    {
        var id = await SubmitAsync();

        Assert.Equal(id, (await _world.As(_world.EmployeeA).SendAsync(new GetTicketQuery(id))).Ok().Id);
        Assert.True((await _world.As(_world.HelpDeskB).SendAsync(new GetTicketQuery(id))).Ok().CanManage);
        Assert.True((await _world.As(_world.Admin).SendAsync(new GetTicketQuery(id))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeB).SendAsync(new GetTicketQuery(id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await _world.As(_world.EmployeeA).SendAsync(new ListAllTicketsQuery())).Failure());

        Assert.Single((await _world.As(_world.EmployeeA).SendAsync(new ListMyTicketsQuery())).Items);
        Assert.Empty((await _world.As(_world.EmployeeB).SendAsync(new ListMyTicketsQuery())).Items);
        Assert.Single((await _world.As(_world.HelpDeskB).SendAsync(new ListAllTicketsQuery())).Ok().Items);
    }

    [Theory]
    [InlineData("Тест employee.a", true)]
    [InlineData("employee.a  тест", true)]
    [InlineData("Не відкривається документ", true)]
    [InlineData("документ employee.a", true)]
    [InlineData("Тест employee.b", false)]
    public async Task Requests_are_searched_by_both_names_of_the_author_and_the_words_of_the_subject(string term, bool isFound)
    {
        await SubmitAsync();

        var found = (await _world.As(_world.HelpDeskB).SendAsync(new ListAllTicketsQuery { Search = term })).Ok();

        Assert.Equal(isFound ? 1 : 0, found.TotalCount);
    }

    [Fact]
    public async Task Every_handler_hears_about_a_new_request()
    {
        await SubmitAsync();

        var told = _world.NotificationEvents.Received.Where(static r => r.Notification.Kind == NotificationKind.TicketCreated).Select(static r => r.UserId).ToHashSet();
        Assert.Equal(new[] { _world.HelpDeskB.Id, _world.Admin.Id }.Order(), told.Order());
        Assert.DoesNotContain(_world.EmployeeA.Id, told);
    }

    [Fact]
    public async Task A_handler_whose_address_nobody_proved_gets_no_e_mail_about_a_request()
    {
        // Review R1-X01: the e-mail quotes the request and names its author; an address changed since (by an administrator,
        // in the profile) may be a mistyped one of a stranger.
        _world.Admin.EmailConfirmed = true;
        _world.HelpDeskB.EmailConfirmed = false;
        _world.Master.SaveChanges();

        await SubmitAsync();

        Assert.Equal([_world.Admin.Email], _world.Emails.Sent.Select(static e => e.To));
    }

    [Fact]
    public async Task Every_handler_but_the_author_gets_an_email_in_their_language()
    {
        _world.HelpDeskB.SetLanguage("en");
        _world.Db.SaveChanges();
        _world.Admin.EmailConfirmed = true;
        _world.HelpDeskB.EmailConfirmed = true;
        _world.Master.SaveChanges();

        var id = await SubmitAsync();

        var emails = _world.Emails.Sent.ToDictionary(static e => e.To);
        Assert.Equal(new[] { _world.Admin.Email, _world.HelpDeskB.Email }.Order(), emails.Keys.Order());
        var english = emails[_world.HelpDeskB.Email!];
        var ukrainian = emails[_world.Admin.Email!];
        Assert.StartsWith("New support request No.", english.Subject, StringComparison.Ordinal);
        Assert.Contains("Open the request", english.Html, StringComparison.Ordinal);
        Assert.StartsWith("Нове звернення до підтримки №", ukrainian.Subject, StringComparison.Ordinal);
        Assert.EndsWith("Не відкривається документ", ukrainian.Subject, StringComparison.Ordinal);

        // A link to the request and the beginning of its description, in both bodies.
        Assert.Contains($"https://odc.test/requests/{id}", ukrainian.Html, StringComparison.Ordinal);
        Assert.Contains($"https://odc.test/requests/{id}", ukrainian.Text, StringComparison.Ordinal);
        Assert.Contains("Після натискання нічого не відбувається.", ukrainian.Text, StringComparison.Ordinal);

        // The author with their position, read in their home organization (requests live in the master database).
        Assert.Contains("Підрозділ A-HR", ukrainian.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_first_answer_of_a_handler_takes_the_request_and_reaches_the_author()
    {
        var id = await SubmitAsync();

        Assert.True((await _world.As(_world.HelpDeskB).SendAsync(new CommentOnTicketCommand(id, "Перевіряємо", []))).IsSuccess);

        var ticket = (await _world.As(_world.EmployeeA).SendAsync(new GetTicketQuery(id))).Ok();
        Assert.Equal(TicketStatus.InProgress, ticket.Status);
        Assert.Equal(_world.HelpDeskB.Id, ticket.Assignee?.Id);
        Assert.Equal(2, ticket.Messages.Count(static m => m.Kind == TicketMessageKind.Comment));
        Assert.Contains(_world.NotificationEvents.Received, r => r.UserId == _world.EmployeeA.Id && r.Notification.Kind == NotificationKind.TicketReply);
    }

    [Fact]
    public async Task An_answer_of_the_author_opens_a_resolved_request_again_for_its_handler()
    {
        var id = await SubmitAsync();
        var handler = _world.As(_world.HelpDeskB);
        await handler.SendAsync(new CommentOnTicketCommand(id, "Виправлено", []));
        Assert.True((await handler.SendAsync(new ChangeTicketStatusCommand(id, TicketStatus.Resolved))).IsSuccess);
        _world.NotificationEvents.Received.Clear();

        Assert.True((await _world.As(_world.EmployeeA).SendAsync(new CommentOnTicketCommand(id, "Помилка повторюється", []))).IsSuccess);

        Assert.Equal(TicketStatus.InProgress, (await handler.SendAsync(new GetTicketQuery(id))).Ok().Status);
        var told = Assert.Single(_world.NotificationEvents.Received);
        Assert.Equal(_world.HelpDeskB.Id, told.UserId);
    }

    [Fact]
    public async Task The_author_may_only_close_and_nobody_answers_a_closed_request()
    {
        var id = await SubmitAsync();
        var author = _world.As(_world.EmployeeA);

        Assert.Equal(ErrorType.Validation, (await author.SendAsync(new ChangeTicketStatusCommand(id, TicketStatus.Resolved))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new AssignTicketCommand(id, _world.HelpDeskB.Id))).Failure());
        Assert.True((await author.SendAsync(new ChangeTicketStatusCommand(id, TicketStatus.Closed))).IsSuccess);

        Assert.Equal(ErrorType.Validation, (await author.SendAsync(new CommentOnTicketCommand(id, "Ще одне", []))).Failure());
        Assert.Equal(ErrorType.Validation, (await _world.As(_world.HelpDeskB).SendAsync(new CommentOnTicketCommand(id, "Відповідь", []))).Failure());
        Assert.False((await author.SendAsync(new GetTicketQuery(id))).Ok().CanReply);
    }

    [Fact]
    public async Task A_request_is_assigned_only_to_a_handler_who_hears_about_it()
    {
        var id = await SubmitAsync();
        var admin = _world.As(_world.Admin);

        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new AssignTicketCommand(id, _world.EmployeeB.Id))).Failure());
        Assert.True((await admin.SendAsync(new AssignTicketCommand(id, _world.HelpDeskB.Id))).IsSuccess);

        Assert.Contains(_world.NotificationEvents.Received, r => r.UserId == _world.HelpDeskB.Id && r.Notification.Kind == NotificationKind.TicketAssigned);
        Assert.Equal(new[] { _world.Admin.Id, _world.HelpDeskB.Id }.Order(), (await admin.SendAsync(new ListTicketHandlersQuery())).Ok().Select(static h => h.Id).Order());
    }

    [Fact]
    public async Task Opening_a_request_reads_its_notifications_and_a_refused_change_tells_nobody()
    {
        var id = await SubmitAsync();
        var handler = _world.As(_world.HelpDeskB);
        Assert.Equal(1, await handler.SendAsync(new CountUnreadNotificationsQuery()));

        (await handler.SendAsync(new GetTicketQuery(id))).Ok();
        Assert.Equal(0, await _world.As(_world.HelpDeskB).SendAsync(new CountUnreadNotificationsQuery()));

        _world.NotificationEvents.Received.Clear();
        Assert.Equal(ErrorType.Validation, (await handler.SendAsync(new ChangeTicketStatusCommand(id, TicketStatus.New))).Failure());
        Assert.Empty(_world.NotificationEvents.Received);
    }

    [Fact]
    public async Task Files_of_a_request_are_checked_and_served_only_to_those_who_see_it()
    {
        var refused = await _world.As(_world.EmployeeA).SendAsync(Request(File("run.exe")));
        Assert.Equal(ErrorType.Validation, refused.Failure());
        Assert.Empty(_world.Files.Stored);

        var id = (await _world.As(_world.EmployeeA).SendAsync(Request(File("log.txt")))).Ok();
        var file = Assert.Single((await _world.As(_world.EmployeeA).SendAsync(new GetTicketQuery(id))).Ok().Messages[0].Attachments);

        Assert.True((await _world.As(_world.HelpDeskB).SendAsync(new DownloadTicketAttachmentQuery(id, file.Id, false))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeB).SendAsync(new DownloadTicketAttachmentQuery(id, file.Id, false))).Failure());
    }

    [Fact]
    public async Task A_handler_changes_the_category_and_priority_of_a_request()
    {
        var id = await SubmitAsync();

        Assert.True((await _world.As(_world.HelpDeskB).SendAsync(new ClassifyTicketCommand(id, TicketCategory.Access, TicketPriority.Critical))).IsSuccess);
        Assert.True((await _world.As(_world.HelpDeskB).SendAsync(new ClassifyTicketCommand(id, TicketCategory.Access, TicketPriority.Critical))).IsSuccess);

        var ticket = _world.Master.Tickets.Single(t => t.Id == id);
        Assert.Equal(TicketCategory.Access, ticket.Category);
        Assert.Equal(TicketPriority.Critical, ticket.Priority);
    }

    [Fact]
    public async Task Unknown_categories_or_priorities_are_refused()
    {
        var id = await SubmitAsync();
        var handler = _world.As(_world.HelpDeskB);

        Assert.Equal(ErrorType.Validation, (await handler.SendAsync(new ClassifyTicketCommand(id, (TicketCategory)42, TicketPriority.Low))).Failure());
        Assert.Equal(ErrorType.Validation, (await handler.SendAsync(new ClassifyTicketCommand(id, TicketCategory.Bug, (TicketPriority)(-1)))).Failure());
        Assert.Equal(TicketPriority.High, _world.Master.Tickets.Single(t => t.Id == id).Priority);
    }

    [Fact]
    public async Task Only_handlers_classify_requests_and_an_unknown_one_is_not_found()
    {
        var id = await SubmitAsync();

        Assert.Equal(ErrorType.Forbidden, (await _world.As(_world.EmployeeA).SendAsync(new ClassifyTicketCommand(id, TicketCategory.Other, TicketPriority.Low))).Failure());
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.HelpDeskB).SendAsync(new ClassifyTicketCommand(Guid.NewGuid(), TicketCategory.Other, TicketPriority.Low))).Failure());
        Assert.Equal(TicketCategory.Bug, _world.Master.Tickets.Single(t => t.Id == id).Category);
    }

    [Fact]
    public async Task A_refused_request_leaves_no_files_behind()
    {
        var author = _world.As(_world.EmployeeA);

        var blank = await author.SendAsync(new SubmitTicketCommand(TicketCategory.Bug, TicketPriority.High, " ", "Опис", [File("log.txt")]));
        var mixed = await author.SendAsync(Request(File("log.txt"), File("run.exe")));
        var crowd = await author.SendAsync(Request([.. Enumerable.Range(0, TicketMessage.MaxAttachments + 1).Select(static i => File($"{i}.txt"))]));

        Assert.Equal(ErrorType.Validation, blank.Failure());
        Assert.Equal(ErrorType.Validation, mixed.Failure());
        Assert.Equal(ErrorType.Validation, crowd.Failure());
        Assert.Empty(_world.Files.Stored);
        Assert.Empty(_world.Master.Tickets);
    }

    [Fact]
    public async Task An_answer_needs_a_text_or_a_file_and_a_refused_one_leaves_no_files_behind()
    {
        var id = await SubmitAsync();
        var author = _world.As(_world.EmployeeA);
        var comments = _world.Master.TicketMessages.Count();

        Assert.True((await author.SendAsync(new CommentOnTicketCommand(id, null, [File("screen.txt")]))).IsSuccess);
        var stored = _world.Files.Stored.Count;
        Assert.Equal(1, stored);

        Assert.Equal(ErrorType.Validation, (await author.SendAsync(new CommentOnTicketCommand(id, " ", []))).Failure());
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(new CommentOnTicketCommand(id, new string('а', TicketMessage.BodyMaxLength + 1), [File("log.txt")]))).Failure());
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(new CommentOnTicketCommand(id, "Ось", [File("log.txt"), File("run.exe")]))).Failure());
        Assert.Equal(stored, _world.Files.Stored.Count);
        Assert.Equal(comments + 1, _world.Master.TicketMessages.Count());
    }

    [Fact]
    public async Task A_long_request_opens_with_its_newest_messages_and_the_description_and_goes_back_in_parts()
    {
        // Audit RATE-05: a request returned its whole history, which its author could make endless.
        var id = await SubmitAsync();
        var start = DateTimeOffset.UtcNow;
        var written = Enumerable.Range(1, (TicketService.HistoryPageSize * 2) + 5)
            .Select(i => new TicketMessage(id, _world.EmployeeA.Id, $"Повідомлення {i}", [], start.AddSeconds(i)))
            .ToList();
        _world.Master.TicketMessages.AddRange(written);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var author = _world.As(_world.EmployeeA);

        var ticket = (await author.SendAsync(new GetTicketQuery(id))).Ok();

        Assert.True(ticket.HasEarlier);
        Assert.Equal("Після натискання нічого не відбувається.", ticket.Description?.Body);
        Assert.Equal(TicketService.HistoryPageSize, ticket.Messages.Count);
        Assert.Equal(written[^1].Id, ticket.Messages[^1].Id);

        var read = ticket.Messages.Select(static m => m.Id).ToList();
        for (var more = true; more;)
        {
            var part = (await author.SendAsync(new GetTicketHistoryQuery(id, read[0]))).Ok();
            Assert.InRange(part.Messages.Count, 1, TicketService.HistoryPageSize);
            read.InsertRange(0, part.Messages.Select(static m => m.Id));
            more = part.HasEarlier;
        }

        Assert.Equal(written.Select(static m => m.Id), read.Skip(1));
        Assert.Equal(ticket.Description?.Id, read[0]);
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeB).SendAsync(new GetTicketHistoryQuery(id, read[^1]))).Failure());
    }

    [Fact]
    public async Task A_short_request_comes_whole()
    {
        var id = await SubmitAsync();

        var ticket = (await _world.As(_world.EmployeeA).SendAsync(new GetTicketQuery(id))).Ok();

        Assert.False(ticket.HasEarlier);
        Assert.Null(ticket.Description);
        Assert.Single(ticket.Messages);
    }

    [Fact]
    public async Task A_request_takes_no_files_beyond_the_share_of_its_author_or_onto_a_full_disk()
    {
        // Audit RATE-01: requests had no quota at all.
        var author = _world.As(_world.EmployeeA, static services => services.AddSingleton(Options.Create(new StorageQuotaOptions { RequestsPersonMegabytes = 1 })));
        var id = (await author.SendAsync(Request(Large()))).Ok();

        var refused = await author.SendAsync(new CommentOnTicketCommand(id, "Ще один", [Large()]));
        Assert.Equal((ErrorType.Conflict, StorageQuota.ErrorCode), (refused.Failure(), refused.Error?.Code));
        Assert.Equal(StorageQuota.ErrorCode, (await author.SendAsync(Request(Large()))).Error?.Code);
        Assert.Single(_world.Files.Stored);
        Assert.True((await author.SendAsync(new CommentOnTicketCommand(id, "Без файлу", []))).IsSuccess);

        _world.Space.IsLow = true;
        Assert.Equal("storage_low", (await _world.As(_world.EmployeeB).SendAsync(Request(File("log.txt")))).Error?.Code);
    }

    [Fact]
    public async Task A_person_who_handles_requests_no_more_hears_nothing_of_the_ones_they_took()
    {
        // Audit OBJ-05: the assignee stayed a recipient after losing the right, with the text of every answer.
        var id = await SubmitAsync();
        Assert.True((await _world.As(_world.HelpDeskB).SendAsync(new CommentOnTicketCommand(id, "Беру в роботу", []))).IsSuccess);
        _world.HelpDesk.SetPermissions([Permissions.Documents.View]);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        _world.NotificationEvents.Received.Clear();

        Assert.True((await _world.As(_world.EmployeeA).SendAsync(new CommentOnTicketCommand(id, "Особисті дані", []))).IsSuccess);

        // Those who handle requests now hear instead, so the answer is not lost.
        Assert.Equal([_world.Admin.Id], _world.NotificationEvents.Received.Select(static r => r.UserId));
    }

    [Fact]
    public async Task Only_the_author_and_the_handlers_answer_a_request()
    {
        var id = await SubmitAsync();

        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeB).SendAsync(new CommentOnTicketCommand(id, "Я теж", []))).Failure());
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.HelpDeskB).SendAsync(new CommentOnTicketCommand(Guid.NewGuid(), "Відповідь", []))).Failure());
        Assert.Equal(TicketStatus.New, _world.Master.Tickets.Single(t => t.Id == id).Status);
    }

    [Fact]
    public async Task Handlers_filter_search_and_sort_the_requests()
    {
        var bug = await SubmitAsync();
        var colleague = _world.As(_world.EmployeeB);
        var access = (await colleague.SendAsync(new SubmitTicketCommand(TicketCategory.Access, TicketPriority.Critical, "Немає доступу до звітів", "Опис", []))).Ok();
        var question = (await colleague.SendAsync(new SubmitTicketCommand(TicketCategory.Question, TicketPriority.Low, "Як додати підписанта", "Опис", []))).Ok();
        var handler = _world.As(_world.HelpDeskB);
        Assert.True((await handler.SendAsync(new CommentOnTicketCommand(access, "Беру в роботу", []))).IsSuccess);
        Assert.True((await handler.SendAsync(new ChangeTicketStatusCommand(question, TicketStatus.Resolved))).IsSuccess);

        async Task<Guid[]> ListAsync(ListAllTicketsQuery query) => [.. (await handler.SendAsync(query)).Ok().Items.Select(static t => t.Id)];

        // The filters: the state, the category, the open ones, the ones the handler took.
        Assert.Equal([access], await ListAsync(new() { Status = TicketStatus.InProgress }));
        Assert.Equal([question], await ListAsync(new() { Category = TicketCategory.Question }));
        Assert.Equal([access], await ListAsync(new() { AssignedToMe = true }));
        Assert.Equal(new[] { bug, access }.Order(), (await ListAsync(new() { OpenOnly = true })).Order());

        // The search: a number with or without its sign, the subject, the author's name or address.
        var number = _world.Master.Tickets.AsNoTracking().Single(t => t.Id == access).Number;
        Assert.Equal([access], await ListAsync(new() { Search = $"№{number}" }));
        Assert.Equal([access], await ListAsync(new() { Search = $"{number}" }));
        Assert.Equal([bug], await ListAsync(new() { Search = "документ" }));
        Assert.Equal(new[] { access, question }.Order(), (await ListAsync(new() { Search = "employee.b" })).Order());

        // The orders: by number, priority, state and creation either way; the latest activity first by default.
        Assert.Equal([bug, access, question], await ListAsync(new() { SortBy = "number" }));
        Assert.Equal([question, access, bug], await ListAsync(new() { SortBy = "number", Descending = true }));
        Assert.Equal([question, bug, access], await ListAsync(new() { SortBy = "priority" }));
        Assert.Equal([bug, access, question], await ListAsync(new() { SortBy = "status" }));
        Assert.Equal([question, access, bug], await ListAsync(new() { SortBy = "created", Descending = true }));
        Assert.Equal((await ListAsync(new() { SortBy = "updated" })).Reverse(), await ListAsync(new()));
    }

    [Fact]
    public async Task Requests_are_sorted_by_category_author_and_assignee_the_latest_activity_first_among_equals()
    {
        var bug = await SubmitAsync();
        var colleague = _world.As(_world.EmployeeB);
        var access = (await colleague.SendAsync(new SubmitTicketCommand(TicketCategory.Access, TicketPriority.Normal, "Немає доступу до звітів", "Опис", []))).Ok();
        var question = (await colleague.SendAsync(new SubmitTicketCommand(TicketCategory.Question, TicketPriority.Normal, "Як додати підписанта", "Опис", []))).Ok();
        var idea = (await colleague.SendAsync(new SubmitTicketCommand(TicketCategory.Suggestion, TicketPriority.Normal, "Темна тема", "Опис", []))).Ok();
        var other = (await colleague.SendAsync(new SubmitTicketCommand(TicketCategory.Other, TicketPriority.Normal, "Подяка", "Опис", []))).Ok();
        var handler = _world.As(_world.HelpDeskB);
        Assert.True((await handler.SendAsync(new AssignTicketCommand(bug, _world.HelpDeskB.Id))).IsSuccess);
        Assert.True((await handler.SendAsync(new AssignTicketCommand(access, _world.Admin.Id))).IsSuccess);

        async Task<Guid[]> ListAsync(string sortBy, bool descending)
            => [.. (await handler.SendAsync(new ListAllTicketsQuery { SortBy = sortBy, Descending = descending })).Ok().Items.Select(static t => t.Id)];

        // The categories stand as the form lists them, not by their English names.
        Assert.Equal([bug, idea, question, access, other], await ListAsync("category", descending: false));
        Assert.Equal([other, access, question, idea, bug], await ListAsync("category", descending: true));

        // employee.a before employee.b; the four of employee.b by their latest activity either way.
        Assert.Equal([bug, access, other, idea, question], await ListAsync("author", descending: false));
        Assert.Equal([access, other, idea, question, bug], await ListAsync("author", descending: true));

        // admin before help.b; what nobody handles stands last either way.
        Assert.Equal([access, bug, other, idea, question], await ListAsync("assignee", descending: false));
        Assert.Equal([bug, access, other, idea, question], await ListAsync("assignee", descending: true));
    }

    /// <summary>
    /// Builds a request.
    /// </summary>
    /// <param name="files">The attached files.</param>
    /// <returns>The request.</returns>
    private static SubmitTicketCommand Request(params FileUpload[] files)
        => new(TicketCategory.Bug, TicketPriority.High, "Не відкривається документ", "Після натискання нічого не відбувається.", files);

    /// <summary>
    /// Builds an uploaded file of a few bytes.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <returns>The upload.</returns>
    private static FileUpload File(string name) => new(new MemoryStream([1, 2, 3]), name, "application/octet-stream", 3);

    /// <summary>
    /// Builds an uploaded text file of 700 KB.
    /// </summary>
    /// <returns>The upload.</returns>
    private static FileUpload Large()
    {
        var content = new byte[700_000];
        Array.Fill(content, (byte)'a');
        return new FileUpload(new MemoryStream(content), "log.txt", "text/plain", content.Length);
    }

    /// <summary>
    /// Submits a request of EmployeeA.
    /// </summary>
    /// <returns>The request.</returns>
    private async Task<Guid> SubmitAsync() => (await _world.As(_world.EmployeeA).SendAsync(Request())).Ok();
}
