using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// Finds the people of one organization it is time to remind of the last day of a resolution (scoped), by the rules and the
/// settings of the deadlines of documents (<see cref="DeadlineOptions"/>): some days ahead, on the last day, then once a day
/// at most so many times, never on the day they were assigned or the day was moved. The marks and the event are one save, so
/// neither a second server nor a crash repeats or loses a reminder. A document its author took back reminds of nothing.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="domainEvents">Raises the events (the outbox takes them with the save).</param>
/// <param name="options">When to remind.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ResolutionReminders(OrganizationDbContext db, DomainEvents domainEvents, IOptions<DeadlineOptions> options, TimeProvider timeProvider)
{
    /// <summary>
    /// How many people are read at once.
    /// </summary>
    internal const int BatchSize = 200;

    /// <summary>
    /// The most batches of one round; what is left waits for the next one.
    /// </summary>
    private const int MaxBatches = 200;

    /// <summary>
    /// Reminds whoever it is time to.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many people are reminded.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (TimeZoneInfo.ConvertTime(now, KyivTime.Zone).Hour < options.Value.NotBeforeHour)
        {
            return 0;
        }

        var today = DeadlineRules.DayOf(now);
        var reminded = 0;
        for (var batch = 0; batch < MaxBatches; batch++)
        {
            var due = await FindAsync(today, cancellationToken);
            foreach (var resolution in due.GroupBy(static d => d.ResolutionId))
            {
                reminded += await RemindAsync(resolution.Key, [.. resolution], today, cancellationToken);
            }

            if (due.Count < BatchSize)
            {
                break;
            }
        }

        return reminded;
    }

    /// <summary>
    /// Finds the next people to remind.
    /// </summary>
    /// <param name="today">Today, in Kyiv time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The parts, the earliest day first.</returns>
    private Task<List<DuePart>> FindAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var startOfToday = KyivTime.StartOfDay(today);
        var horizon = today.AddDays(options.Value.RemindBeforeDays);
        var most = options.Value.MaxOverdueNotices;
        var documents = db.Documents;
        var notices = db.ResolutionNotices;
        var changes = db.ResolutionDueChanges;
        return ResolutionParts.Awaited(db)
            .Where(a => a.DueOn != null && a.DueOn <= horizon)
            .Where(a => documents.Any(d => d.Id == a.Resolution!.DocumentId && d.SubmittedAt != null))
            .Where(a => !notices.Any(n => n.AssigneeId == a.Id && n.DueOn == a.DueOn && n.Day == today))
            .Where(a => (a.DueOn < today && notices.Count(n => n.AssigneeId == a.Id && n.DueOn == a.DueOn && n.Kind == DeadlineNoticeKind.Overdue) < most)
                || (a.DueOn >= today
                    && a.AssignedAt < startOfToday
                    && !changes.Any(c => c.ResolutionId == a.ResolutionId && c.ChangedAt >= startOfToday)
                    && (a.DueOn == today || !notices.Any(n => n.AssigneeId == a.Id && n.DueOn == a.DueOn && n.Kind == DeadlineNoticeKind.Ahead))))
            .OrderBy(static a => a.DueOn)
            .ThenBy(static a => a.ResolutionId)
            .ThenBy(static a => a.Id)
            .Take(BatchSize)
            .Select(static a => new DuePart(a.Id, a.ResolutionId, a.UserId, a.DueOn!.Value))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Marks the people of one resolution and raises its event, in one save.
    /// </summary>
    /// <param name="resolutionId">The resolution.</param>
    /// <param name="parts">Their parts.</param>
    /// <param name="today">Today, in Kyiv time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many are reminded: none when another server was first.</returns>
    private async Task<int> RemindAsync(Guid resolutionId, IReadOnlyList<DuePart> parts, DateOnly today, CancellationToken cancellationToken)
    {
        foreach (var part in parts)
        {
            var kind = part.DueOn == today ? DeadlineNoticeKind.DueDay : DeadlineNoticeKind.Ahead;
            if (part.DueOn < today)
            {
                kind = DeadlineNoticeKind.Overdue;
            }

            db.ResolutionNotices.Add(new ResolutionNotice(part.Id, part.DueOn, today, kind));
        }

        List<Guid> soon = [.. parts.Where(p => p.DueOn >= today).Select(static p => p.UserId)];
        List<Guid> overdue = [.. parts.Where(p => p.DueOn < today).Select(static p => p.UserId)];
        domainEvents.Raise(new ResolutionDue(resolutionId, soon, overdue));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return parts.Count;
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsRace(exception) || DatabaseErrors.IsForeignKeyViolation(exception))
        {
            // Another server reminded one of them first, or somebody was taken off: the next batch reads who is left.
            db.DiscardChanges();
            return 0;
        }
    }

    /// <summary>
    /// A part it is time to remind of.
    /// </summary>
    /// <param name="Id">The part.</param>
    /// <param name="ResolutionId">The resolution.</param>
    /// <param name="UserId">The person.</param>
    /// <param name="DueOn">The last day.</param>
    private sealed record DuePart(Guid Id, Guid ResolutionId, Guid UserId, DateOnly DueOn);
}
