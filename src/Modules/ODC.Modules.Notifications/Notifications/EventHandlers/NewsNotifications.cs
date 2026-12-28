using ODC.Modules.Communication.Contracts.Events;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Tells the author of a comment about a reply to it (never about their own reply), in the organization they work in: the
/// news are the cabinet's own, like the requests to the support. A reply whose text changed is quoted as it is now.
/// </summary>
/// <param name="facts">Reads the article and the reply (the Communication module).</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class NewsNotifications(INewsFacts facts, INotifier notifier) : IDomainEventHandler<NewsCommentPosted>, IDomainEventHandler<NewsCommentEdited>
{
    /// <inheritdoc />
    public async Task HandleAsync(NewsCommentPosted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.ParentAuthorId is not { } parentAuthor || parentAuthor == domainEvent.AuthorId)
        {
            return;
        }

        if (await facts.GetReplyAsync(domainEvent.ArticleId, domainEvent.CommentId, cancellationToken) is not { } reply)
        {
            return;
        }

        var link = $"/news/{reply.ArticleSlug}#comment-{domainEvent.CommentId}";
        var draft = new NotificationDraft(NotificationKind.NewsReply, domainEvent.AuthorId, domainEvent.ArticleId, reply.ArticleTitle, reply.Body, link) { SourceId = domainEvent.CommentId };
        await notifier.NotifyWhereTheyWorkAsync(draft, [parentAuthor], cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(NewsCommentEdited domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var reply = await facts.GetReplyAsync(domainEvent.ArticleId, domainEvent.CommentId, cancellationToken);

        // Every signed-in person reads the news and their discussions, so whoever was told of the reply may read it now.
        await notifier.RequoteAsync(domainEvent.CommentId, reply?.Body, null, cancellationToken);
    }
}
