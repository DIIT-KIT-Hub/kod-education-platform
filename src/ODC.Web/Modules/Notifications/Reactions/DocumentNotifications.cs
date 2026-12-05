using ODC.Web.Messaging;
using ODC.Web.Modules.Documents.Contracts;
using ODC.Web.Modules.Notifications.Domain;
using ODC.Web.Shared.Identity;

namespace ODC.Web.Modules.Notifications.Reactions;

/// <summary>
/// Tells the signers whose turn came that a document waits for them (once per sending for signing), and the author when
/// the document got every signature or a signer declined it.
/// </summary>
/// <param name="facts">Reads where the signing stands (the Documents module).</param>
/// <param name="currentUser">The one who acted.</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class DocumentNotifications(IDocumentFacts facts, ICurrentUser currentUser, INotifier notifier)
    : IDomainEventHandler<DocumentSigningProgressed>
{
    /// <inheritdoc />
    public async Task HandleAsync(DocumentSigningProgressed domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.SigningAsync(domainEvent.DocumentId, cancellationToken) is not { } document)
        {
            return;
        }

        // The one who acted has seen the document: their own notifications about it are done.
        if (currentUser.Id is { } me)
        {
            await notifier.MarkReadAsync(me, document.Id, cancellationToken);
        }

        var subject = $"{document.RegistrationNumber} · {document.Title}";
        var link = $"/documents/{document.Id}";
        switch (document.Stage)
        {
            case DocumentSigningStage.InSigning:
                var toSign = new NotificationDraft(NotificationKind.DocumentToSign, currentUser.Id, document.Id, subject, document.Description, link) { OnceSince = document.SubmittedAt };
                await notifier.NotifyAsync(toSign, document.AwaitingSigners, cancellationToken);
                break;
            case DocumentSigningStage.Signed:
                var signed = new NotificationDraft(NotificationKind.DocumentSigned, currentUser.Id, document.Id, subject, null, link) { OnceSince = document.CompletedAt };
                await notifier.NotifyAsync(signed, [document.AuthorId], cancellationToken);
                break;
            case DocumentSigningStage.Rejected:
                var rejected = new NotificationDraft(NotificationKind.DocumentRejected, currentUser.Id, document.Id, subject, document.RejectionComment, link) { OnceSince = document.CompletedAt };
                await notifier.NotifyAsync(rejected, [document.AuthorId], cancellationToken);
                break;
        }
    }
}
