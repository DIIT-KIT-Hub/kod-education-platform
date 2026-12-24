using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Contracts.Events;
using ODC.Modules.Communication.Reactions.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Communication.UnitTests.Chats;

/// <summary>
/// The rules of a chat message without a database: its content, files, editing, forwarding and deleting.
/// </summary>
public sealed class ChatMessageDomainTests
{
    /// <summary>
    /// The moment of the changes.
    /// </summary>
    private static readonly DateTimeOffset Moment = new(2026, 10, 25, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The chat of the messages.
    /// </summary>
    private static readonly Guid ChatId = Guid.CreateVersion7();

    /// <summary>
    /// The author of the messages.
    /// </summary>
    private static readonly Guid Author = Guid.CreateVersion7();

    [Fact]
    public void A_text_message_keeps_its_formatted_body_and_trimmed_text()
    {
        var message = Text("<p><b>Привіт</b></p>", "  Привіт  ");

        Assert.Equal(("<p><b>Привіт</b></p>", "Привіт", ChatMessageKind.Text), (message.Body, message.Text, message.Kind));
        Assert.Null(message.EditedAt);
    }

    [Fact]
    public void A_message_needs_a_text_or_a_file()
    {
        Assert.Equal("Напишіть повідомлення або додайте файл.", Assert.Throws<DomainException>(() => Text("<p></p>", "   ")).Message);

        var photo = new ChatMessage(ChatId, 1, Author, Guid.NewGuid(), "<p></p>", " ", [File("photo.png")]);

        Assert.Equal((string.Empty, string.Empty), (photo.Body, photo.Text));
        var attachment = Assert.Single(photo.Attachments);
        Assert.Equal((photo.Id, ChatId, 0), (attachment.MessageId, attachment.ChatId, attachment.Position));
    }

    [Fact]
    public void A_message_keeps_to_its_length_and_number_of_files()
    {
        Assert.Throws<DomainException>(() => Text("x", new string('а', ChatMessage.TextMaxLength + 1)));
        Assert.Throws<DomainException>(() => Text(new string('x', ChatMessage.BodyMaxLength + 1), "а"));
        Assert.Equal(ChatMessage.TextMaxLength, Text("x", new string('а', ChatMessage.TextMaxLength)).Text.Length);

        var files = Enumerable.Range(0, ChatMessage.MaxAttachments + 1).Select(static i => File($"{i}.pdf")).ToList();
        Assert.Throws<DomainException>(() => new ChatMessage(ChatId, 1, Author, Guid.NewGuid(), "x", "x", files));
        var message = new ChatMessage(ChatId, 1, Author, Guid.NewGuid(), "x", "x", files[1..]);
        Assert.Equal(Enumerable.Range(0, ChatMessage.MaxAttachments), message.Attachments.Select(static a => a.Position));
    }

    [Fact]
    public void A_file_has_content_and_keeps_only_its_own_name()
    {
        Assert.Equal("Файл порожній.", Assert.Throws<DomainException>(() => new ChatAttachment(ChatAttachmentKind.File, "a.pdf", "application/pdf", 0, "key", null, null, null)).Message);
        Assert.Throws<DomainException>(() => new ChatAttachment(ChatAttachmentKind.File, "a.pdf", "application/pdf", 10, " ", null, null, null));

        Assert.Equal("report.pdf", new ChatAttachment(ChatAttachmentKind.File, "../../secret/report.pdf", "application/pdf", 10, "key", null, null, null).FileName);
    }

    [Fact]
    public void An_edit_changes_the_content_and_marks_the_time()
    {
        var message = Text("<p>Було</p>", "Було");

        message.Edit("<p>Стало</p>", "Стало", Moment);

        Assert.Equal(("<p>Стало</p>", "Стало", (DateTimeOffset?)Moment), (message.Body, message.Text, message.EditedAt));
        Assert.Throws<DomainException>(() => message.Edit("<p></p>", string.Empty, Moment));
    }

    [Fact]
    public void An_edit_is_announced_without_its_text_and_only_when_the_text_changed()
    {
        // Review R4-C03: a notification may quote the former text.
        var message = Text("<p>Пароль 12345</p>", "Пароль 12345");

        message.Edit("<p><b>Пароль 12345</b></p>", " Пароль 12345 ", Moment);
        Assert.Empty(message.TakeIntegrationEvents());

        message.Edit("<p>Нічого</p>", "Нічого", Moment);
        Assert.Equal(new ChatMessageEdited(ChatId, message.Id), Assert.Single(message.TakeIntegrationEvents()));
    }

    [Fact]
    public void A_forwarded_a_deleted_or_a_system_message_cannot_be_edited()
    {
        var forwarded = Text("x", "x");
        forwarded.MarkForwarded(Guid.CreateVersion7());
        var deleted = Text("x", "x");
        deleted.Delete();
        var system = new ChatMessage(ChatId, 1, Author, ChatEvent.Renamed, "Нова назва");

        Assert.Equal("Переслане повідомлення не можна змінити.", Assert.Throws<DomainException>(() => forwarded.Edit("y", "y", Moment)).Message);
        Assert.Equal("Це повідомлення не можна змінити.", Assert.Throws<DomainException>(() => deleted.Edit("y", "y", Moment)).Message);
        Assert.Throws<DomainException>(() => system.Edit("y", "y", Moment));
        Assert.Throws<DomainException>(() => system.MarkForwarded(Author));
    }

    [Fact]
    public void Deleting_leaves_a_placeholder_and_hands_back_the_files_once()
    {
        var message = new ChatMessage(ChatId, 1, Author, Guid.NewGuid(), "<p>x</p>", "x", [File("a.pdf"), File("b.pdf")]);

        var removed = message.Delete();

        Assert.Equal(["a.pdf", "b.pdf"], removed.Select(static a => a.FileName));
        Assert.True(message.IsDeleted);
        Assert.Equal((string.Empty, string.Empty), (message.Body, message.Text));
        Assert.Empty(message.Attachments);
        Assert.Throws<DomainException>(() => message.Delete());
        Assert.Throws<DomainException>(() => new ChatMessage(ChatId, 2, Author, ChatEvent.MemberLeft, null).Delete());
    }

    [Fact]
    public void A_system_message_records_the_event_with_its_details_cut_to_the_length()
    {
        var message = new ChatMessage(ChatId, 3, Author, ChatEvent.MembersAdded, new string('а', ChatMessage.TextMaxLength + 10));

        Assert.Equal((ChatMessageKind.System, (ChatEvent?)ChatEvent.MembersAdded, 3L), (message.Kind, message.Event, message.Sequence));
        Assert.Equal(ChatMessage.TextMaxLength, message.Text.Length);
        Assert.Null(message.ClientId);
        Assert.Equal(string.Empty, new ChatMessage(ChatId, 4, Author, ChatEvent.Created, null).Text);
    }

    [Fact]
    public void A_reaction_is_replaced_by_the_next_one()
    {
        var reaction = new ChatReaction(Guid.CreateVersion7(), Author, ReactionKind.Like, Moment);

        reaction.Change(ReactionKind.Love, Moment.AddMinutes(1));

        Assert.Equal((ReactionKind.Love, Moment.AddMinutes(1), Author), (reaction.Kind, reaction.CreatedAt, reaction.UserId));
    }

    /// <summary>
    /// A text message.
    /// </summary>
    /// <param name="body">The formatted body.</param>
    /// <param name="text">The plain text.</param>
    /// <returns>The message.</returns>
    private static ChatMessage Text(string body, string text) => new(ChatId, 1, Author, Guid.NewGuid(), body, text, []);

    /// <summary>
    /// A stored file.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <returns>The file.</returns>
    private static ChatAttachment File(string name) => new(ChatAttachmentKind.File, name, "application/pdf", 100, $"chats/{name}", null, null, null);
}
