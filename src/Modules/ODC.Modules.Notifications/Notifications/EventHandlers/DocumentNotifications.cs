using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Tells the participants whose stage opened what a document asks of them — to sign, approve or acknowledge it, or nothing
/// but to know of it — (once per sending), and the author when the document went through its route or someone declined it.
/// Whoever it stopped waiting for (declined by another participant, withdrawn by the author) has that request marked read.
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

        // The one who acted has seen the document: their own notifications about it are done. A request that only went to
        // another person (a substitute, a replacement, a step somebody was found for) is nobody's act.
        var isHandover = domainEvent.Step == DocumentProgressStep.HandedOver;
        var actor = isHandover ? null : domainEvent.UserId;
        if (actor is { } person)
        {
            await notifier.MarkReadAsync(person, document.Id, cancellationToken);
        }

        // A document declined, withdrawn or completed waits for nobody: those it asked are told so by the badge.
        (NotificationKind Kind, IReadOnlyList<Guid> People)[] told =
        [
            (NotificationKind.DocumentToSign, StandIns.With(document.AwaitingSigners, document.Substitutes)),
            (NotificationKind.DocumentToSeal, StandIns.With(document.AwaitingSealers ?? [], document.Substitutes)),
            (NotificationKind.DocumentToApprove, StandIns.With(document.AwaitingApprovers, document.Substitutes)),
            (NotificationKind.DocumentToAcknowledge, StandIns.With(document.AwaitingReaders, document.Substitutes)),
            (NotificationKind.DocumentForInformation, document.Informed),
        ];
        foreach (var (kind, people) in told)
        {
            await notifier.SettleAsync(document.Id, kind, people, cancellationToken);
        }

        var subject = DocumentSubject.Of(document.RegistrationNumber, document.Title);
        var link = $"/documents/{document.Id}";

        // Nobody is told of a document they no longer see (a former member, review R2-T02): the facts leave them out.
        IReadOnlyList<Guid> author = document.AuthorSeesIt ? [document.AuthorId] : [];

        // The last stage may hold people who are only told of the document: it opens as the route completes.
        if (document.Stage is DocumentSigningStage.InSigning or DocumentSigningStage.Signed or DocumentSigningStage.Approved)
        {
            foreach (var (kind, people) in told.Where(static t => t.People.Count > 0))
            {
                var draft = new NotificationDraft(kind, actor, document.Id, subject, document.Description, link) { OnceSince = document.SubmittedAt };
                await notifier.NotifyAsync(draft, people, cancellationToken);
            }
        }

        switch (document.Stage)
        {
            case DocumentSigningStage.Signed:
                var signed = new NotificationDraft(NotificationKind.DocumentSigned, domainEvent.UserId, document.Id, subject, null, link) { OnceSince = document.CompletedAt };
                await notifier.NotifyAsync(signed, author, cancellationToken);
                break;
            case DocumentSigningStage.Approved:
                var approved = new NotificationDraft(NotificationKind.DocumentApproved, domainEvent.UserId, document.Id, subject, null, link) { OnceSince = document.CompletedAt };
                await notifier.NotifyAsync(approved, author, cancellationToken);
                break;
            case DocumentSigningStage.Rejected:
                var rejected = new NotificationDraft(NotificationKind.DocumentRejected, domainEvent.UserId, document.Id, subject, document.RejectionComment, link) { OnceSince = document.CompletedAt };
                await notifier.NotifyAsync(rejected, author, cancellationToken);
                break;
        }
    }
}
