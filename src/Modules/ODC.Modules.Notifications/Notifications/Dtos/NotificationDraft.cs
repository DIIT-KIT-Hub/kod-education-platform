using ODC.Modules.Notifications.Notifications.Domain;

namespace ODC.Modules.Notifications.Notifications.Dtos;

/// <summary>
/// What to tell the recipients of a notification.
/// </summary>
/// <param name="Kind">What happened.</param>
/// <param name="ActorId">Who did it (never notified about their own action).</param>
/// <param name="EntityId">The document, article, chat or request concerned.</param>
/// <param name="Subject">The title of what is concerned.</param>
/// <param name="Preview">The start of the text.</param>
/// <param name="Link">The address of the page to open.</param>
public sealed record NotificationDraft(NotificationKind Kind, Guid? ActorId, Guid EntityId, string Subject, string? Preview, string Link)
{
    /// <summary>
    /// Gets a machine value the client shows translated (the new state of a request).
    /// </summary>
    public string? Code { get; init; }

    /// <summary>
    /// Gets a value indicating whether events collect in the unread notification of the same kind about the same thing
    /// (messages of a chat) instead of adding one each.
    /// </summary>
    public bool Collect { get; init; }

    /// <summary>
    /// Gets the moment from which a recipient is told only once (a document to sign: once per sending for signing).
    /// </summary>
    public DateTimeOffset? OnceSince { get; init; }

    /// <summary>
    /// Gets the chat message or the comment the preview quotes (its deletion erases the quote).
    /// </summary>
    public Guid? SourceId { get; init; }

    /// <summary>
    /// Gets the outbox message whose delivery notifies (taken from the delivery when not given; carried into the
    /// recipients' other organizations).
    /// </summary>
    public Guid? OriginId { get; init; }

    /// <summary>
    /// Gets how much later than usual the notification goes outside the cabinet: many people told of one thing are told in
    /// turns, so their e-mails do not take the queue from everybody else's.
    /// </summary>
    public TimeSpan DeliverAfter { get; init; }
}
