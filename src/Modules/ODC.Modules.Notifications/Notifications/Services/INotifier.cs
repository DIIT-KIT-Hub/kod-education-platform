using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;

namespace ODC.Modules.Notifications.Notifications.Services;

/// <summary>
/// Creates the notifications of other features (news replies, documents to sign, chats, requests) after their change was
/// saved and delivers them to the open pages. A failure is logged and never fails the change that caused it.
/// </summary>
internal interface INotifier
{
    /// <summary>
    /// Notifies people (the actor and inactive accounts are skipped).
    /// </summary>
    /// <param name="draft">What to tell.</param>
    /// <param name="recipients">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when saved.</returns>
    Task NotifyAsync(NotificationDraft draft, IReadOnlyCollection<Guid> recipients, CancellationToken cancellationToken);

    /// <summary>
    /// Notifies people wherever they work: each in their home organization (about something of the master database: a
    /// request to the platform support, a reply under the news).
    /// </summary>
    /// <param name="draft">What to tell.</param>
    /// <param name="recipients">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when saved.</returns>
    Task NotifyWhereTheyWorkAsync(NotificationDraft draft, IReadOnlyCollection<Guid> recipients, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the unread notifications of a user about something read (they opened the chat or the request): where it
    /// lives (the organization of the request), else in the user's home organization (requests to the support and
    /// replies under the news are told there); never by walking every organization of the user.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="entityId">The document, article, chat or request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when saved.</returns>
    Task MarkReadAsync(Guid userId, Guid entityId, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the unread notifications of one kind about something read for everyone they no longer concern (a document
    /// that stopped waiting for their signature), in the organization of the scope.
    /// </summary>
    /// <param name="entityId">What they concern.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="concerned">The people they still concern.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when saved.</returns>
    Task SettleAsync(Guid entityId, NotificationKind kind, IReadOnlyCollection<Guid> concerned, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes every notification about something that was deleted: in the organization of the scope, or, in a scope of the
    /// master database (an article of the news), in every active organization, since anybody may have been told of it.
    /// </summary>
    /// <param name="entityId">What they concern.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when saved.</returns>
    Task ForgetAsync(Guid entityId, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes every notification about the organization's work a person got up to a moment, read ones too, in the
    /// organization of the scope; what was still to go outside the cabinet about them goes with them. Those about the
    /// platform (requests to the support, replies under the news) stay.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="until">The last moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when deleted.</returns>
    Task ForgetForAsync(Guid person, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>
    /// Erases what notifications quote of a deleted chat message (the organization of the scope) or comment under the news
    /// (a scope of the master database: every active organization).
    /// </summary>
    /// <param name="sourceId">The message or the comment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when saved.</returns>
    Task EraseContentAsync(Guid sourceId, CancellationToken cancellationToken);

    /// <summary>
    /// Quotes the present text of an edited chat message or comment in the notifications about it, read ones too, where
    /// <see cref="EraseContentAsync"/> would erase it. One that tells of a newer message already keeps its text. Only
    /// whoever may still read the source gets its new text: the notification of anybody else, who was told of it while
    /// they could, quotes nothing from then on (review R4-D01: an edit brought its text to people taken out of the chat).
    /// </summary>
    /// <param name="sourceId">The message or the comment.</param>
    /// <param name="preview">Its text now; blank or <see langword="null"/> when nothing is left to quote.</param>
    /// <param name="readers">The people who may read the source now (the present audience of a chat), or
    /// <see langword="null"/> when everybody told of it still may (a comment under the news, which anybody reads).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when saved.</returns>
    Task RequoteAsync(Guid sourceId, string? preview, IReadOnlyCollection<Guid>? readers, CancellationToken cancellationToken);

    /// <summary>
    /// Erases what the notifications of people quote of something that no longer concerns them, read ones too, in the
    /// organization of the scope.
    /// </summary>
    /// <param name="entityId">What they concern.</param>
    /// <param name="people">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when saved.</returns>
    Task EraseForAsync(Guid entityId, IReadOnlyCollection<Guid> people, CancellationToken cancellationToken);
}
