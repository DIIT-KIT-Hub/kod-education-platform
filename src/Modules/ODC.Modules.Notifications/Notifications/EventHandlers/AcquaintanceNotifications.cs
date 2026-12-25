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
/// Tells the people of a round of acquaintance that a document waits for them, and reminds those who have not acknowledged
/// it. A round has up to 2000 people: they are read and saved batch by batch, a second delivery of the event leaves out
/// whoever was already told, and what goes outside the cabinet is spread over time, a batch a minute. The notification is
/// about the round, not the document: opening the card answers nothing, only the acknowledgement does. A reminder repeats
/// the unread notification instead of adding another one.
/// </summary>
/// <param name="facts">Reads the rounds.</param>
/// <param name="notifier">Creates notifications.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AcquaintanceNotifications(IAcquaintanceFacts facts, INotifier notifier, TimeProvider timeProvider)
    : IDomainEventHandler<AcquaintanceRequested>, IDomainEventHandler<AcquaintanceReminderDue>, IDomainEventHandler<AcquaintanceClosed>
{
    /// <summary>
    /// How much later than the batch before a batch is told outside the cabinet.
    /// </summary>
    private static readonly TimeSpan BatchPause = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    public async Task HandleAsync(AcquaintanceRequested domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetRoundAsync(domainEvent.RoundId, cancellationToken) is not { IsOpen: true } round)
        {
            return;
        }

        var draft = DraftOf(NotificationKind.DocumentToAcquaint, round.StartedById, round);
        await TellAsync(draft, round.RoundId, domainEvent.FirstBatch, domainEvent.LastBatch, null, cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(AcquaintanceReminderDue domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetRoundAsync(domainEvent.RoundId, cancellationToken) is not { IsOpen: true } round)
        {
            return;
        }

        var isOverdue = round.DueAt < timeProvider.GetUtcNow();
        if (isOverdue)
        {
            // One notification of a round at a time: the one that says it is late takes the place of the first.
            await notifier.SettleAsync(round.RoundId, NotificationKind.DocumentToAcquaint, [], cancellationToken);
        }

        var draft = DraftOf(isOverdue ? NotificationKind.AcquaintanceOverdue : NotificationKind.DocumentToAcquaint, null, round);
        await TellAsync(draft, round.RoundId, 1, round.Batches, domainEvent.AddedBefore, cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleAsync(AcquaintanceClosed domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        await notifier.SettleAsync(domainEvent.RoundId, NotificationKind.DocumentToAcquaint, [], cancellationToken);
        await notifier.SettleAsync(domainEvent.RoundId, NotificationKind.AcquaintanceOverdue, [], cancellationToken);
    }

    /// <summary>
    /// What the people of a round are told.
    /// </summary>
    /// <param name="kind">What about.</param>
    /// <param name="actorId">Who asks them, when it is a person.</param>
    /// <param name="round">The round.</param>
    /// <returns>The draft; its code is the Kyiv day of the deadline.</returns>
    private static NotificationDraft DraftOf(NotificationKind kind, Guid? actorId, AcquaintanceFactsDto round)
        => new(kind, actorId, round.RoundId, DocumentSubject.Of(round.RegistrationNumber, round.Title), null, $"/documents/{round.DocumentId}")
        {
            Code = round.DueAt is { } due ? TimeZoneInfo.ConvertTime(due, KyivTime.Zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            Collect = true,
        };

    /// <summary>
    /// Tells the people of some batches the round still waits for.
    /// </summary>
    /// <param name="draft">What to tell.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="first">The first batch.</param>
    /// <param name="last">The last one.</param>
    /// <param name="addedBefore">Only people added before this moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task TellAsync(NotificationDraft draft, Guid roundId, int first, int last, DateTimeOffset? addedBefore, CancellationToken cancellationToken)
    {
        for (var batch = first; batch <= last; batch++)
        {
            var people = await facts.GetAwaitedAsync(roundId, batch, addedBefore, cancellationToken);
            await notifier.NotifyAsync(draft with { DeliverAfter = (batch - first) * BatchPause }, people, cancellationToken);
        }
    }
}
