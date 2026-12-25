using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Notifications.Notifications.Domain;

/// <summary>
/// A notification of a user: what happened (<see cref="Kind"/>), who did it, what it concerns and where to look. The
/// texts are data (the title of a document, the start of a comment); the client translates the kind. Messages of one
/// chat collect in one unread notification (<see cref="Count"/>). Not audited: a notification follows from an
/// audited change, and reading one changes nothing of the organization's data.
/// </summary>
[AuditIgnore]
public sealed class Notification : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Subject"/>.
    /// </summary>
    public const int SubjectMaxLength = 300;

    /// <summary>
    /// Maximum length of <see cref="Preview"/>.
    /// </summary>
    public const int PreviewMaxLength = 300;

    /// <summary>
    /// Maximum length of <see cref="Link"/>.
    /// </summary>
    public const int LinkMaxLength = 500;

    /// <summary>
    /// Maximum length of <see cref="Code"/>.
    /// </summary>
    public const int CodeMaxLength = 50;

    /// <summary>
    /// Initializes a new instance of the <see cref="Notification"/> class.
    /// </summary>
    /// <param name="userId">The recipient.</param>
    /// <param name="kind">What happened.</param>
    /// <param name="actorId">Who did it.</param>
    /// <param name="entityId">The document, article, chat or request concerned.</param>
    /// <param name="subject">The title of what is concerned.</param>
    /// <param name="preview">The start of the text (a comment, a message, a reason).</param>
    /// <param name="code">A machine value the client shows translated (the new state of a request).</param>
    /// <param name="link">The address of the page to open.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="originId">The outbox message whose delivery made it, if one did.</param>
    /// <param name="sourceId">The chat message or the comment the preview quotes.</param>
    public Notification(Guid userId, NotificationKind kind, Guid? actorId, Guid entityId, string subject, string? preview, string? code, string link, DateTimeOffset moment, Guid? originId = null, Guid? sourceId = null)
    {
        OriginId = originId;
        SourceId = sourceId;
        UserId = userId;
        Kind = kind;
        ActorId = actorId;
        EntityId = entityId;
        Subject = Cut(subject, SubjectMaxLength) ?? string.Empty;
        Preview = QuotationOf(preview);
        Code = Cut(code, CodeMaxLength);
        ArgumentException.ThrowIfNullOrEmpty(link);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(link.Length, LinkMaxLength, nameof(link));
        Link = link;
        Count = 1;
        CreatedAt = moment;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Notification"/> class for EF Core materialization.
    /// </summary>
    private Notification()
    {
        Subject = string.Empty;
        Link = string.Empty;
    }

    /// <summary>
    /// Gets the recipient.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets what happened.
    /// </summary>
    public NotificationKind Kind { get; private set; }

    /// <summary>
    /// Gets who did it (the author of the last message for a chat).
    /// </summary>
    public Guid? ActorId { get; private set; }

    /// <summary>
    /// Gets who did it.
    /// </summary>
    public Member? Actor { get; private set; }

    /// <summary>
    /// Gets the document, article, chat or request concerned.
    /// </summary>
    public Guid EntityId { get; private set; }

    /// <summary>
    /// Gets the title of what is concerned.
    /// </summary>
    public string Subject { get; private set; }

    /// <summary>
    /// Gets the start of the text (a comment, a message, a reason).
    /// </summary>
    public string? Preview { get; private set; }

    /// <summary>
    /// Gets a machine value the client shows translated (the new state of a request).
    /// </summary>
    public string? Code { get; private set; }

    /// <summary>
    /// Gets the address of the page to open.
    /// </summary>
    public string Link { get; private set; }

    /// <summary>
    /// Gets how many events the notification collects (messages of a chat).
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    /// Gets the moment of the last event.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets the moment the recipient read it.
    /// </summary>
    public DateTimeOffset? ReadAt { get; private set; }

    /// <summary>
    /// Gets the outbox message whose delivery made it or added its last event (a second delivery of the same message
    /// finds it and notifies nobody twice).
    /// </summary>
    public Guid? OriginId { get; private set; }

    /// <summary>
    /// Gets the chat message or the comment <see cref="Preview"/> quotes: deleted for everyone, it takes the quote with it.
    /// </summary>
    public Guid? SourceId { get; private set; }

    /// <summary>
    /// The part of a text a notification quotes.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>At most <see cref="PreviewMaxLength"/> characters, or <see langword="null"/> when blank.</returns>
    public static string? QuotationOf(string? text) => Cut(text, PreviewMaxLength);

    /// <summary>
    /// Adds another event to an unread notification (one more message of the same chat, one more comment of a document).
    /// </summary>
    /// <param name="actorId">Who did it.</param>
    /// <param name="subject">The title (a chat may have been renamed).</param>
    /// <param name="preview">The start of the new text.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="originId">The outbox message whose delivery adds it, if one does.</param>
    /// <param name="sourceId">The chat message or comment the new text is of.</param>
    /// <param name="link">Where the notification leads now (the newest comment of a document), or <see langword="null"/> to keep the address.</param>
    /// <param name="code">The machine value as it is now (the day of a reminder), or <see langword="null"/> to keep it.</param>
    public void Repeat(Guid? actorId, string subject, string? preview, DateTimeOffset moment, Guid? originId = null, Guid? sourceId = null, string? link = null, string? code = null)
    {
        if (link is not null)
        {
            ArgumentException.ThrowIfNullOrEmpty(link);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(link.Length, LinkMaxLength, nameof(link));
            Link = link;
        }

        Code = code ?? Code;
        OriginId = originId;
        SourceId = sourceId;
        ActorId = actorId;
        Subject = Cut(subject, SubjectMaxLength) ?? string.Empty;
        Preview = QuotationOf(preview);
        Count++;
        CreatedAt = moment;
    }

    /// <summary>
    /// Quotes the text of its source as it is now: the author changed it.
    /// </summary>
    /// <param name="preview">The present text; blank when nothing is left to quote.</param>
    public void Requote(string? preview) => Preview = QuotationOf(preview);

    /// <summary>
    /// Forgets the quoted text: it was deleted, or is no longer meant for the recipient.
    /// </summary>
    public void ErasePreview() => Preview = null;

    /// <summary>
    /// Marks the notification read.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    /// <returns><see langword="true"/> when it was unread.</returns>
    public bool MarkRead(DateTimeOffset moment)
    {
        if (ReadAt is not null)
        {
            return false;
        }

        ReadAt = moment;
        return true;
    }

    /// <summary>
    /// Shortens a text to a length, ending it with an ellipsis.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <param name="maxLength">The maximum length.</param>
    /// <returns>The text, or <see langword="null"/> when blank.</returns>
    private static string? Cut(string? value, int maxLength)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return text.Length <= maxLength ? text : string.Concat(text.AsSpan(0, maxLength - 1).TrimEnd(), "…");
    }
}
