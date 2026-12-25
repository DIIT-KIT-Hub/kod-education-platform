using System.Globalization;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Reminds the participants a document waits for of its deadline, tells its author when they are past it, and tells both
/// when it was moved. What an event names is checked against the document as it is: whoever acted meanwhile is reminded of
/// nothing, and the reminders that no longer hold are marked read.
/// </summary>
/// <param name="facts">Reads whom the document waits for (the Documents module).</param>
/// <param name="notifier">Creates the notifications.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DocumentDeadlineNotifications(IDocumentFacts facts, INotifier notifier, TimeProvider timeProvider)
    : IDomainEventHandler<DocumentDeadlineDue>, IDomainEventHandler<DocumentDeadlineMoved>, IDomainEventHandler<DocumentSigningProgressed>
{
    /// <inheritdoc />
    public async Task HandleAsync(DocumentDeadlineDue domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetDeadlineAsync(domainEvent.DocumentId, cancellationToken) is not { DueAt: { } dueAt } document)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        await SettleAsync(domainEvent.DocumentId, document, now, cancellationToken);

        // Once a day, whatever the number of events: a document whose participants were found apart has several.
        var today = KyivTime.StartOfDay(DayOf(now));
        var draft = DraftOf(NotificationKind.DocumentDeadlineSoon, null, domainEvent.DocumentId, document) with { Code = CodeOf(dueAt), OnceSince = today };
        if (dueAt >= now)
        {
            await notifier.NotifyAsync(draft, StandIns.With([.. document.Waiting.Intersect(domainEvent.Soon)], document.Substitutes), cancellationToken);
            return;
        }

        List<Guid> overdue = [.. document.Waiting.Intersect(domainEvent.Overdue)];
        await notifier.NotifyAsync(draft with { Kind = NotificationKind.DocumentOverdue }, StandIns.With(overdue, document.Substitutes), cancellationToken);
        if (document.AuthorSeesIt && overdue.Exists(id => id != document.AuthorId))
        {
            await notifier.NotifyAsync(draft with { Kind = NotificationKind.DocumentOverdueForAuthor }, [document.AuthorId], cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task HandleAsync(DocumentDeadlineMoved domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetDeadlineAsync(domainEvent.DocumentId, cancellationToken) is not { DueAt: { } dueAt } document)
        {
            return;
        }

        await SettleAsync(domainEvent.DocumentId, document, timeProvider.GetUtcNow(), cancellationToken);
        var reason = await facts.GetDeadlineReasonAsync(domainEvent.DocumentId, domainEvent.ChangeId, cancellationToken);
        var draft = DraftOf(NotificationKind.DocumentDeadlineMoved, domainEvent.ActorId, domainEvent.DocumentId, document) with { Code = CodeOf(dueAt), Preview = reason };
        IReadOnlyList<Guid> author = document.AuthorSeesIt ? [document.AuthorId] : [];
        await notifier.NotifyAsync(draft, [.. StandIns.With(document.Waiting, document.Substitutes).Union(author)], cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(DocumentSigningProgressed domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetDeadlineAsync(domainEvent.DocumentId, cancellationToken) is { } document)
        {
            await SettleAsync(domainEvent.DocumentId, document, timeProvider.GetUtcNow(), cancellationToken);
        }
    }

    /// <summary>
    /// The Kyiv day of a moment.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The day.</returns>
    private static DateOnly DayOf(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).DateTime);

    /// <summary>
    /// The deadline as the client reads it: its day in Kyiv time.
    /// </summary>
    /// <param name="dueAt">The deadline.</param>
    /// <returns>The day (<c>2027-01-12</c>).</returns>
    private static string CodeOf(DateTimeOffset dueAt) => DayOf(dueAt).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// What a notification about the document says.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="actorId">Who caused it, if anybody did.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="document">Its facts.</param>
    /// <returns>The draft.</returns>
    private static NotificationDraft DraftOf(NotificationKind kind, Guid? actorId, Guid documentId, DocumentDeadlineFactsDto document)
        => new(kind, actorId, documentId, DocumentSubject.Of(document.RegistrationNumber, document.Title), null, $"/documents/{documentId}");

    /// <summary>
    /// Marks read what the document no longer asks: of those who acted, and what another deadline made untrue.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="document">Its facts.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task SettleAsync(Guid documentId, DocumentDeadlineFactsDto document, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var isOverdue = document.Waiting.Count > 0 && document.DueAt < now;
        IReadOnlyList<Guid> nobody = [];
        IReadOnlyList<Guid> author = [document.AuthorId];
        var asked = StandIns.With(document.Waiting, document.Substitutes);
        await notifier.SettleAsync(documentId, NotificationKind.DocumentDeadlineSoon, isOverdue ? nobody : asked, cancellationToken);
        await notifier.SettleAsync(documentId, NotificationKind.DocumentOverdue, isOverdue ? asked : nobody, cancellationToken);
        await notifier.SettleAsync(documentId, NotificationKind.DocumentOverdueForAuthor, isOverdue ? author : nobody, cancellationToken);
        await notifier.SettleAsync(documentId, NotificationKind.DocumentDeadlineMoved, [.. asked, document.AuthorId], cancellationToken);
    }
}
