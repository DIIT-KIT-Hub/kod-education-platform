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
/// Tells the executor of a citizen's appeal that it is theirs, and them and whoever watches over it that its deadline comes
/// or has passed. A notification names the index and the subject, never the applicant. What an event says is checked against
/// the appeal as it is, and what no longer holds is marked read.
/// </summary>
/// <param name="facts">Reads the appeal (the Documents module).</param>
/// <param name="notifier">Creates the notifications.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealNotifications(IAppealFacts facts, INotifier notifier, TimeProvider timeProvider)
    : IDomainEventHandler<AppealProgressed>, IDomainEventHandler<AppealDue>
{
    /// <inheritdoc />
    public async Task HandleAsync(AppealProgressed domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetAsync(domainEvent.AppealId, cancellationToken) is not { } appeal)
        {
            return;
        }

        var executors = ExecutorsOf(appeal);
        await SettleAsync(domainEvent.AppealId, appeal, executors, cancellationToken);
        if (domainEvent.Step == AppealStep.Assigned && executors.Count > 0)
        {
            await notifier.NotifyAsync(DraftOf(NotificationKind.AppealAssigned, domainEvent.ActorId, domainEvent.AppealId, appeal), executors, cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task HandleAsync(AppealDue domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (await facts.GetAsync(domainEvent.AppealId, cancellationToken) is not { } appeal)
        {
            return;
        }

        var executors = ExecutorsOf(appeal);
        await SettleAsync(domainEvent.AppealId, appeal, executors, cancellationToken);
        if (!appeal.IsOpen)
        {
            return;
        }

        // Once a day, whatever the number of deliveries.
        var kind = appeal.IsOverdue ? NotificationKind.AppealOverdue : NotificationKind.AppealDueSoon;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), KyivTime.Zone).DateTime);
        var draft = DraftOf(kind, null, domainEvent.AppealId, appeal) with { OnceSince = KyivTime.StartOfDay(today) };
        await notifier.NotifyAsync(draft, [.. executors.Union(appeal.Managers)], cancellationToken);
    }

    /// <summary>
    /// Who carries the appeal out: its executor and who stands in for them, while it is open.
    /// </summary>
    /// <param name="appeal">The facts of the appeal.</param>
    /// <returns>The people.</returns>
    private static IReadOnlyList<Guid> ExecutorsOf(AppealFactsDto appeal)
        => appeal is { IsOpen: true, ExecutorId: { } executor } ? StandIns.With([executor], appeal.Substitutes) : [];

    /// <summary>
    /// What a notification about the appeal says.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="actorId">Who caused it, if anybody did.</param>
    /// <param name="id">The appeal.</param>
    /// <param name="appeal">Its facts.</param>
    /// <returns>The draft.</returns>
    private static NotificationDraft DraftOf(NotificationKind kind, Guid? actorId, Guid id, AppealFactsDto appeal)
        => new(kind, actorId, id, DocumentSubject.Of(appeal.Index, appeal.Subject), null, $"/appeals/{id}") { Code = appeal.DueOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };

    /// <summary>
    /// Marks read what the appeal no longer asks.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="appeal">Its facts.</param>
    /// <param name="executors">Who carries it out.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task SettleAsync(Guid id, AppealFactsDto appeal, IReadOnlyList<Guid> executors, CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> nobody = [];
        IReadOnlyList<Guid> watched = appeal.IsOpen ? [.. executors.Union(appeal.Managers)] : nobody;
        await notifier.SettleAsync(id, NotificationKind.AppealAssigned, executors, cancellationToken);
        await notifier.SettleAsync(id, NotificationKind.AppealDueSoon, appeal.IsOverdue ? nobody : watched, cancellationToken);
        await notifier.SettleAsync(id, NotificationKind.AppealOverdue, appeal.IsOverdue ? watched : nobody, cancellationToken);
    }
}
