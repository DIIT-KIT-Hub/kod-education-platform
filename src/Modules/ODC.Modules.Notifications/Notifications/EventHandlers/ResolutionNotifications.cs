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
/// Tells people of the resolutions given to them, returned to them and running out of time, and their authors of the
/// reports. The notifications are about the resolution, not its document, and quote neither its text nor a report. What an
/// event names is checked against the resolution as it is: whoever reported meanwhile is reminded of nothing, and what no
/// longer holds is marked read.
/// </summary>
/// <param name="facts">Reads the resolution (the Documents module).</param>
/// <param name="notifier">Creates the notifications.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ResolutionNotifications(IResolutionFacts facts, INotifier notifier, TimeProvider timeProvider)
    : IDomainEventHandler<ResolutionProgressed>, IDomainEventHandler<ResolutionDue>
{
    /// <inheritdoc />
    public async Task HandleAsync(ResolutionProgressed domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var id = domainEvent.ResolutionId;
        if (await facts.GetAsync(id, cancellationToken) is not { } resolution)
        {
            return;
        }

        await SettleAsync(id, resolution, cancellationToken);
        var actor = domainEvent.ActorId;
        IReadOnlyList<Guid> author = resolution.AuthorWorksHere ? [resolution.AuthorId] : [];
        switch (domainEvent.Step)
        {
            // Whoever was taken off, or reported, before the event was delivered is asked nothing.
            case ResolutionStep.Assigned or ResolutionStep.PeopleChanged when resolution.IsActive:
                List<Guid> asked = [.. domainEvent.People.Intersect(resolution.People).Except(resolution.Reported)];
                await notifier.NotifyAsync(DraftOf(NotificationKind.ResolutionAssigned, actor, id, resolution) with { Code = CodeOf(resolution.DueOn) }, StandIns.With(asked, resolution.Substitutes), cancellationToken);
                break;
            case ResolutionStep.Reported when domainEvent.People.Intersect(resolution.Reported).Any():
                await notifier.NotifyAsync(DraftOf(NotificationKind.ResolutionReported, actor, id, resolution), author, cancellationToken);
                break;
            case ResolutionStep.Returned:
                List<Guid> again = [.. domainEvent.People.Intersect(resolution.Waiting)];
                await notifier.NotifyAsync(DraftOf(NotificationKind.ResolutionReturned, actor, id, resolution), StandIns.With(again, resolution.Substitutes), cancellationToken);
                break;
            case ResolutionStep.Done:
                await notifier.NotifyAsync(DraftOf(NotificationKind.ResolutionDone, actor, id, resolution), domainEvent.People, cancellationToken);
                break;
            case ResolutionStep.DueMoved when resolution.IsActive && domainEvent.ChangeId is { } change:
                var draft = DraftOf(NotificationKind.ResolutionDueMoved, actor, id, resolution) with
                {
                    Code = CodeOf(resolution.DueOn),
                    Preview = await facts.GetDueReasonAsync(id, change, cancellationToken),
                };
                await notifier.NotifyAsync(draft, StandIns.With(resolution.Waiting, resolution.Substitutes), cancellationToken);
                break;
        }
    }

    /// <inheritdoc />
    public async Task HandleAsync(ResolutionDue domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var id = domainEvent.ResolutionId;
        if (await facts.GetAsync(id, cancellationToken) is not { DueOn: { } dueOn } resolution)
        {
            return;
        }

        await SettleAsync(id, resolution, cancellationToken);

        // Once a day, whatever the number of events: people found apart have several.
        var today = Today();
        var draft = DraftOf(NotificationKind.ResolutionDueSoon, null, id, resolution) with { Code = CodeOf(dueOn, resolution.WorkingDays), OnceSince = KyivTime.StartOfDay(today) };
        if (dueOn >= today)
        {
            await notifier.NotifyAsync(draft, StandIns.With([.. resolution.Waiting.Intersect(domainEvent.Soon)], resolution.Substitutes), cancellationToken);
            return;
        }

        List<Guid> overdue = [.. resolution.Waiting.Intersect(domainEvent.Overdue)];
        await notifier.NotifyAsync(draft with { Kind = NotificationKind.ResolutionOverdue }, StandIns.With(overdue, resolution.Substitutes), cancellationToken);
        if (resolution.IsControlled && resolution.AuthorWorksHere && overdue.Count > 0)
        {
            await notifier.NotifyAsync(draft with { Kind = NotificationKind.ResolutionOverdueForAuthor }, [resolution.AuthorId], cancellationToken);
        }
    }

    /// <summary>
    /// The last day as the client reads it.
    /// </summary>
    /// <param name="dueOn">The day.</param>
    /// <returns>The day (<c>2027-01-12</c>), or <see langword="null"/>.</returns>
    private static string? CodeOf(DateOnly? dueOn) => dueOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// The last day as the client reads it, with the working days left to it or passed since.
    /// </summary>
    /// <param name="dueOn">The day.</param>
    /// <param name="workingDays">The working days.</param>
    /// <returns>The day and the number (<c>2027-01-12;3</c>), or the day alone.</returns>
    private static string? CodeOf(DateOnly dueOn, int? workingDays)
        => workingDays is { } days ? string.Create(CultureInfo.InvariantCulture, $"{dueOn:yyyy-MM-dd};{days}") : CodeOf(dueOn);

    /// <summary>
    /// What a notification about the resolution says.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="actorId">Who caused it, if anybody did.</param>
    /// <param name="id">The resolution.</param>
    /// <param name="resolution">Its facts.</param>
    /// <returns>The draft.</returns>
    private static NotificationDraft DraftOf(NotificationKind kind, Guid? actorId, Guid id, ResolutionFactsDto resolution)
        => new(kind, actorId, id, DocumentSubject.Of(resolution.RegistrationNumber, resolution.Title), null, $"/documents/{resolution.DocumentId}#resolution-{id}");

    /// <summary>
    /// Today, in Kyiv time.
    /// </summary>
    /// <returns>The day.</returns>
    private DateOnly Today() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), KyivTime.Zone).DateTime);

    /// <summary>
    /// Marks read what the resolution no longer asks: of those who reported or were taken off, and what another day or its
    /// closing made untrue.
    /// </summary>
    /// <param name="id">The resolution.</param>
    /// <param name="resolution">Its facts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task SettleAsync(Guid id, ResolutionFactsDto resolution, CancellationToken cancellationToken)
    {
        var isOverdue = resolution.Waiting.Count > 0 && resolution.DueOn < Today();
        IReadOnlyList<Guid> nobody = [];
        IReadOnlyList<Guid> author = [resolution.AuthorId];
        var asked = StandIns.With(resolution.Waiting, resolution.Substitutes);
        IReadOnlyList<Guid> told = resolution.IsActive ? [.. asked.Union(resolution.People.Except(resolution.Reported))] : nobody;
        await notifier.SettleAsync(id, NotificationKind.ResolutionAssigned, told, cancellationToken);
        await notifier.SettleAsync(id, NotificationKind.ResolutionReturned, asked, cancellationToken);
        await notifier.SettleAsync(id, NotificationKind.ResolutionReported, resolution.Reported.Count > 0 ? author : nobody, cancellationToken);
        await notifier.SettleAsync(id, NotificationKind.ResolutionDueSoon, isOverdue ? nobody : asked, cancellationToken);
        await notifier.SettleAsync(id, NotificationKind.ResolutionOverdue, isOverdue ? asked : nobody, cancellationToken);
        await notifier.SettleAsync(id, NotificationKind.ResolutionOverdueForAuthor, isOverdue ? author : nobody, cancellationToken);
        await notifier.SettleAsync(id, NotificationKind.ResolutionDueMoved, asked, cancellationToken);
    }
}
