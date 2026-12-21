using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Events;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Communication.UnitTests.Tickets;

/// <summary>
/// The rules of a request to the support without a database: who writes, the automatic changes of its state, the
/// handler, the classification and the events.
/// </summary>
public sealed class TicketDomainTests
{
    /// <summary>
    /// The moment of the submission.
    /// </summary>
    private static readonly DateTimeOffset Submitted = new(2026, 10, 25, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The author of the request.
    /// </summary>
    private static readonly Guid Author = Guid.CreateVersion7();

    /// <summary>
    /// A handler of requests.
    /// </summary>
    private static readonly Guid Handler = Guid.CreateVersion7();

    [Fact]
    public void A_submitted_request_is_new_with_its_description_and_tells_the_handlers()
    {
        var (ticket, description) = Submit();

        Assert.Equal((TicketStatus.New, "Не працює друк", Submitted, Submitted), (ticket.Status, ticket.Subject, ticket.CreatedAt, ticket.LastActivityAt));
        Assert.True(ticket.IsOpen);
        Assert.Equal((TicketMessageKind.Comment, "Принтер мовчить", Author, ticket.Id), (description.Kind, description.Body, description.AuthorId, description.TicketId));
        var submitted = Assert.IsType<TicketSubmitted>(Assert.Single(ticket.TakeDomainEvents()));
        Assert.Equal((ticket.Id, Author, "Принтер мовчить"), (submitted.TicketId, submitted.AuthorId, submitted.Description));
    }

    [Fact]
    public void A_request_needs_a_known_category_and_priority_a_subject_and_a_description()
    {
        Assert.Throws<DomainException>(() => Ticket.Submit(Author, (TicketCategory)99, TicketPriority.Normal, "Тема", "Опис", [], Submitted));
        Assert.Throws<DomainException>(() => Ticket.Submit(Author, TicketCategory.Bug, (TicketPriority)99, "Тема", "Опис", [], Submitted));
        Assert.Throws<DomainException>(() => Ticket.Submit(Author, TicketCategory.Bug, TicketPriority.Normal, " ", "Опис", [], Submitted));
        Assert.Throws<DomainException>(() => Ticket.Submit(Author, TicketCategory.Bug, TicketPriority.Normal, "Тема", " ", [], Submitted));
    }

    [Fact]
    public void The_first_answer_of_a_handler_assigns_them_and_starts_the_work()
    {
        var (ticket, _) = Submit();

        var entries = ticket.Comment(Handler, "Оператор", isHandler: true, "Дивимось", [], Submitted.AddHours(1));

        Assert.Equal([TicketMessageKind.Assigned, TicketMessageKind.StatusChanged, TicketMessageKind.Comment], entries.Select(static e => e.Kind));
        Assert.Equal("Оператор", entries[0].Body);
        Assert.Equal(TicketStatus.InProgress, entries[1].Status);
        Assert.Equal((TicketStatus.InProgress, (Guid?)Handler, Submitted.AddHours(1)), (ticket.Status, ticket.AssigneeId, ticket.LastActivityAt));
    }

    [Fact]
    public void The_first_answer_of_another_handler_keeps_the_assigned_one()
    {
        var (ticket, _) = Submit();
        var assigned = Guid.CreateVersion7();
        ticket.Assign(Handler, assigned, "Призначений", Submitted);

        var entries = ticket.Comment(Handler, "Оператор", isHandler: true, "Дивимось", [], Submitted.AddHours(1));

        Assert.Equal([TicketMessageKind.StatusChanged, TicketMessageKind.Comment], entries.Select(static e => e.Kind));
        Assert.Equal((Guid?)assigned, ticket.AssigneeId);
    }

    [Theory]
    [InlineData(TicketStatus.WaitingForAuthor, true)]
    [InlineData(TicketStatus.Resolved, true)]
    [InlineData(TicketStatus.InProgress, false)]
    [InlineData(TicketStatus.New, false)]
    public void An_answer_of_the_author_takes_a_waiting_or_resolved_request_back_to_work(TicketStatus status, bool reopened)
    {
        var (ticket, _) = Submit();
        if (status != TicketStatus.New)
        {
            ticket.ChangeStatus(Handler, isHandler: true, status, Submitted);
        }

        var entries = ticket.Comment(Author, "Автор", isHandler: false, "Ще не працює", [], Submitted.AddDays(1));

        Assert.Equal(reopened ? 2 : 1, entries.Count);
        Assert.Equal(reopened ? TicketStatus.InProgress : status, ticket.Status);
        Assert.Null(ticket.ClosedAt);
    }

    [Fact]
    public void A_stranger_never_writes_and_nobody_writes_in_a_closed_request()
    {
        var (ticket, _) = Submit();

        Assert.Equal("Звернення не знайдено.", Assert.Throws<DomainException>(() => ticket.Comment(Guid.CreateVersion7(), "Сторонній", isHandler: false, "x", [], Submitted)).Message);
        ticket.ChangeStatus(Author, isHandler: false, TicketStatus.Closed, Submitted.AddDays(1));

        Assert.False(ticket.IsOpen);
        Assert.Equal((DateTimeOffset?)Submitted.AddDays(1), ticket.ClosedAt);
        Assert.Throws<DomainException>(() => ticket.Comment(Author, "Автор", isHandler: false, "x", [], Submitted.AddDays(2)));
        Assert.Throws<DomainException>(() => ticket.Comment(Handler, "Оператор", isHandler: true, "x", [], Submitted.AddDays(2)));
    }

    [Fact]
    public void The_author_may_only_close_the_request_and_a_handler_sets_any_other_state()
    {
        var (ticket, _) = Submit();
        ticket.TakeDomainEvents();

        Assert.Throws<DomainException>(() => ticket.ChangeStatus(Author, isHandler: false, TicketStatus.Resolved, Submitted));
        Assert.Throws<DomainException>(() => ticket.ChangeStatus(Guid.CreateVersion7(), isHandler: false, TicketStatus.Closed, Submitted));
        Assert.Equal("Невідомий статус звернення.", Assert.Throws<DomainException>(() => ticket.ChangeStatus(Handler, isHandler: true, (TicketStatus)99, Submitted)).Message);
        Assert.Equal("Звернення вже має цей статус.", Assert.Throws<DomainException>(() => ticket.ChangeStatus(Handler, isHandler: true, TicketStatus.New, Submitted)).Message);

        var note = ticket.ChangeStatus(Handler, isHandler: true, TicketStatus.Resolved, Submitted.AddHours(2));

        Assert.Equal((TicketMessageKind.StatusChanged, (TicketStatus?)TicketStatus.Resolved, Handler), (note.Kind, note.Status, note.AuthorId));
        Assert.Equal((DateTimeOffset?)Submitted.AddHours(2), ticket.ClosedAt);
        Assert.True(ticket.IsOpen);
        var changed = Assert.IsType<TicketStatusChanged>(Assert.Single(ticket.TakeDomainEvents()));
        Assert.Equal((Handler, TicketStatus.Resolved), (changed.ActorId, changed.Status));
    }

    [Fact]
    public void Assigning_the_same_handler_changes_nothing_and_taking_the_handler_away_tells_nobody()
    {
        var (ticket, _) = Submit();
        ticket.TakeDomainEvents();

        var assigned = ticket.Assign(Author, Handler, "Оператор", Submitted.AddHours(1));
        Assert.Equal(("Оператор", TicketMessageKind.Assigned), (assigned!.Body, assigned.Kind));
        Assert.Equal(Handler, Assert.IsType<TicketAssigned>(Assert.Single(ticket.TakeDomainEvents())).AssigneeId);

        Assert.Null(ticket.Assign(Author, Handler, "Оператор", Submitted.AddHours(2)));
        Assert.Equal(Submitted.AddHours(1), ticket.LastActivityAt);

        var removed = ticket.Assign(Author, null, "ігнорується", Submitted.AddHours(3));
        Assert.Equal(string.Empty, removed!.Body);
        Assert.Null(ticket.AssigneeId);
        Assert.Empty(ticket.TakeDomainEvents());
    }

    [Fact]
    public void The_other_side_of_a_message_is_the_author_and_the_handler()
    {
        var (ticket, _) = Submit();
        var other = Guid.CreateVersion7();

        Assert.Null(ticket.CounterpartsOf(Author));
        Assert.Equal([Author], ticket.CounterpartsOf(Handler));
        ticket.Assign(Handler, Handler, "Оператор", Submitted);

        Assert.Equal([Handler], ticket.CounterpartsOf(Author));
        Assert.Equal([Author], ticket.CounterpartsOf(Handler));
        Assert.Equal([Author, Handler], ticket.CounterpartsOf(other));
    }

    [Fact]
    public void Classifying_changes_only_what_differs()
    {
        var (ticket, _) = Submit();

        Assert.False(ticket.Classify(TicketCategory.Bug, TicketPriority.Normal));
        Assert.True(ticket.Classify(TicketCategory.Access, TicketPriority.Critical));
        Assert.Equal((TicketCategory.Access, TicketPriority.Critical), (ticket.Category, ticket.Priority));
        Assert.Throws<DomainException>(() => ticket.Classify((TicketCategory)99, TicketPriority.Low));
    }

    [Fact]
    public void A_comment_needs_a_text_or_a_file_and_keeps_to_its_limits()
    {
        var (ticket, _) = Submit();
        var file = new TicketAttachment("../скан.pdf", "application/pdf", 10, "tickets/key", null, null, null);

        Assert.Throws<DomainException>(() => ticket.Comment(Author, "Автор", isHandler: false, " \r\n ", [], Submitted));
        Assert.Throws<DomainException>(() => ticket.Comment(Author, "Автор", isHandler: false, new string('а', TicketMessage.BodyMaxLength + 1), [], Submitted));
        var tooMany = Enumerable.Range(0, TicketMessage.MaxAttachments + 1).Select(static _ => new TicketAttachment("a.pdf", "application/pdf", 10, "k", null, null, null)).ToList();
        Assert.Throws<DomainException>(() => ticket.Comment(Author, "Автор", isHandler: false, "x", tooMany, Submitted));
        Assert.Throws<DomainException>(() => new TicketAttachment("a.pdf", "application/pdf", 0, "k", null, null, null));

        var entry = Assert.Single(ticket.Comment(Author, "Автор", isHandler: false, null, [file], Submitted));

        Assert.Equal(string.Empty, entry.Body);
        var attached = Assert.Single(entry.Attachments);
        Assert.Equal(("скан.pdf", entry.Id, ticket.Id), (attached.FileName, attached.MessageId, attached.TicketId));
        Assert.Null(Assert.IsType<TicketCommented>(ticket.TakeDomainEvents()[^1]).Preview);
        Assert.Equal("рядок\nдругий", Assert.Single(ticket.Comment(Author, "Автор", isHandler: false, " рядок\r\nдругий ", [], Submitted)).Body);
    }

    /// <summary>
    /// Submits a request of the author.
    /// </summary>
    /// <returns>The request and its description.</returns>
    private static (Ticket Ticket, TicketMessage Description) Submit()
        => Ticket.Submit(Author, TicketCategory.Bug, TicketPriority.Normal, "  Не працює друк ", "Принтер мовчить", [], Submitted);
}
