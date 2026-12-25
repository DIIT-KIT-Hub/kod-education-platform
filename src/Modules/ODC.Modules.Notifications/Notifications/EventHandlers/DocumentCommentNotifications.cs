using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Tells the author of a document and the people of its route about new comments: one unread notification per document
/// collects them until it is read. The text of a comment is never quoted.
/// </summary>
/// <param name="facts">Reads whom the comment concerns (the Documents module).</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class DocumentCommentNotifications(IDocumentFacts facts, INotifier notifier) : IDomainEventHandler<DocumentCommentPosted>
{
    /// <inheritdoc />
    public async Task HandleAsync(DocumentCommentPosted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var documentId = domainEvent.DocumentId;
        if (await facts.GetCommentAsync(documentId, domainEvent.CommentId, cancellationToken) is not { } comment)
        {
            // Deleted meanwhile, or its document is.
            return;
        }

        var draft = new NotificationDraft(
            NotificationKind.DocumentComment,
            domainEvent.AuthorId,
            documentId,
            DocumentSubject.Of(comment.RegistrationNumber, comment.Title),
            null,
            $"/documents/{documentId}#comment-{domainEvent.CommentId}") { Collect = true, SourceId = domainEvent.CommentId };
        if (comment.AuthorId is { } author)
        {
            await notifier.NotifyAsync(draft, [author], cancellationToken);
        }

        // The people of the route are told the title they were sent (review R2-C02).
        await notifier.NotifyAsync(draft with { Subject = DocumentSubject.Of(comment.RegistrationNumber, comment.SentTitle) }, comment.Participants, cancellationToken);
    }
}
