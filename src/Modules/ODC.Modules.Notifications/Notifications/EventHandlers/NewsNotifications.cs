using ODC.Modules.Communication.Contracts.Events;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Tells the author of a comment about a reply to it (never about their own reply).
/// </summary>
/// <param name="facts">Reads the article and the reply (the Communication module).</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class NewsNotifications(ICommunicationFacts facts, INotifier notifier) : IDomainEventHandler<NewsCommentPosted>
{
    /// <inheritdoc />
    public async Task HandleAsync(NewsCommentPosted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.ParentAuthorId is not { } parentAuthor || parentAuthor == domainEvent.AuthorId)
        {
            return;
        }

        if (await facts.GetNewsReplyAsync(domainEvent.ArticleId, domainEvent.CommentId, cancellationToken) is not { } reply)
        {
            return;
        }

        var link = $"/news/{reply.ArticleSlug}#comment-{domainEvent.CommentId}";
        var draft = new NotificationDraft(NotificationKind.NewsReply, domainEvent.AuthorId, domainEvent.ArticleId, reply.ArticleTitle, reply.Body, link);
        await notifier.NotifyAsync(draft, [parentAuthor], cancellationToken);
    }
}
