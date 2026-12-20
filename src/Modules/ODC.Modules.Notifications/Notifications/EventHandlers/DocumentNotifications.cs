using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Tells the signers whose turn came that a document waits for them (once per sending for signing), and the author when
/// the document got every signature or a signer declined it. Whoever it stopped waiting for (declined by another signer,
/// withdrawn by the author) has their request to sign marked read.
/// </summary>
/// <param name="facts">Reads where the signing stands (the Documents module).</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class DocumentNotifications(IDocumentFacts facts, INotifier notifier)
    : IDomainEventHandler<DocumentSigningProgressed>
{
    /// <inheritdoc />
    public async Task HandleAsync(DocumentSigningProgressed domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetSigningAsync(domainEvent.DocumentId, cancellationToken) is not { } document)
        {
            return;
        }

        // The one who acted has seen the document: their own notifications about it are done.
        await notifier.MarkReadAsync(domainEvent.ActorId, document.Id, cancellationToken);

        // A document declined, withdrawn or signed waits for nobody: the signers it asked are told so by the badge.
        await notifier.SettleAsync(document.Id, NotificationKind.DocumentToSign, document.AwaitingSigners, cancellationToken);

        var subject = $"{document.RegistrationNumber} · {document.Title}";
        var link = $"/documents/{document.Id}";

        // Nobody is told of a document they no longer see (a former member, review R2-T02): the facts leave them out.
        IReadOnlyList<Guid> author = document.AuthorSeesIt ? [document.AuthorId] : [];
        switch (document.Stage)
        {
            case DocumentSigningStage.InSigning:
                var toSign = new NotificationDraft(NotificationKind.DocumentToSign, domainEvent.ActorId, document.Id, subject, document.Description, link) { OnceSince = document.SubmittedAt };
                await notifier.NotifyAsync(toSign, document.AwaitingSigners, cancellationToken);
                break;
            case DocumentSigningStage.Signed:
                var signed = new NotificationDraft(NotificationKind.DocumentSigned, domainEvent.ActorId, document.Id, subject, null, link) { OnceSince = document.CompletedAt };
                await notifier.NotifyAsync(signed, author, cancellationToken);
                break;
            case DocumentSigningStage.Rejected:
                var rejected = new NotificationDraft(NotificationKind.DocumentRejected, domainEvent.ActorId, document.Id, subject, document.RejectionComment, link) { OnceSince = document.CompletedAt };
                await notifier.NotifyAsync(rejected, author, cancellationToken);
                break;
        }
    }
}
