using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Options;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// Finds the appeals of one organization whose deadline it is time to remind of (scoped): once some days ahead
/// (<see cref="AppealOptions.RemindBeforeDays"/>), on the last day, then once a day as often as the deadlines of documents
/// are (<see cref="DeadlineOptions"/>). The mark and the event are one save, so neither a second server nor a crash repeats
/// or loses a reminder. An appeal registered today is reminded of only when it is late already.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="domainEvents">Raises the events (the outbox takes them with the save).</param>
/// <param name="answers">Settles the appeals whose answer is signed first.</param>
/// <param name="options">How early to remind.</param>
/// <param name="deadlines">When in the day and how often.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealReminders(
    OrganizationDbContext db,
    DomainEvents domainEvents,
    AppealAnswers answers,
    IOptions<AppealOptions> options,
    IOptions<DeadlineOptions> deadlines,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The most appeals of one round; the next one takes the rest.
    /// </summary>
    private const int BatchSize = 500;

    /// <summary>
    /// Reminds of whatever it is time to.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many appeals are reminded of.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        _ = await answers.SettleAsync(null, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (TimeZoneInfo.ConvertTime(now, KyivTime.Zone).Hour < deadlines.Value.NotBeforeHour)
        {
            return 0;
        }

        // Each appeal is a save of its own; what the settling tracked is not saved again with them.
        db.ChangeTracker.Clear();
        var reminded = 0;
        foreach (var appeal in await FindAsync(now, cancellationToken))
        {
            if (await RemindAsync(appeal, now, cancellationToken))
            {
                reminded++;
            }
        }

        return reminded;
    }

    /// <summary>
    /// Finds the appeals to remind of.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The appeals, the earliest deadline first.</returns>
    private Task<List<DueAppeal>> FindAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var today = DeadlineRules.DayOf(now);
        var startOfToday = KyivTime.StartOfDay(today);
        var horizon = today.AddDays(options.Value.RemindBeforeDays);
        var most = deadlines.Value.MaxOverdueNotices;
        var notices = db.AppealNotices;
        return db.Appeals.AsNoTracking()
            .Where(a => (a.State == AppealState.Registered || a.State == AppealState.InWork || a.State == AppealState.Extended) && a.DueOn <= horizon)
            .Where(a => !notices.Any(n => n.AppealId == a.Id && n.DueOn == a.DueOn && n.Day == today))
            .Where(a => (a.DueAt < now && notices.Count(n => n.AppealId == a.Id && n.DueOn == a.DueOn && n.Kind == DeadlineNoticeKind.Overdue) < most)
                || (a.DueAt >= now
                    && a.RegisteredAt < startOfToday
                    && (a.DueOn == today || !notices.Any(n => n.AppealId == a.Id && n.DueOn == a.DueOn && n.Kind == DeadlineNoticeKind.Ahead))))
            .OrderBy(static a => a.DueAt)
            .ThenBy(static a => a.Id)
            .Take(BatchSize)
            .Select(static a => new DueAppeal(a.Id, a.DueOn, a.DueAt))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Marks an appeal and raises its event, in one save.
    /// </summary>
    /// <param name="appeal">The appeal.</param>
    /// <param name="now">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it is reminded of: not when another server was first.</returns>
    private async Task<bool> RemindAsync(DueAppeal appeal, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var today = DeadlineRules.DayOf(now);
        var kind = appeal.DueOn == today ? DeadlineNoticeKind.DueDay : DeadlineNoticeKind.Ahead;
        if (appeal.DueAt < now)
        {
            kind = DeadlineNoticeKind.Overdue;
        }

        db.AppealNotices.Add(new AppealNotice(appeal.Id, appeal.DueOn, today, kind));
        domainEvents.Raise(new AppealDue(appeal.Id));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsRace(exception) || DatabaseErrors.IsForeignKeyViolation(exception))
        {
            db.DiscardChanges();
            return false;
        }
    }

    /// <summary>
    /// An appeal it is time to remind of.
    /// </summary>
    /// <param name="Id">The appeal.</param>
    /// <param name="DueOn">The Kyiv day of its deadline.</param>
    /// <param name="DueAt">The moment of its deadline.</param>
    private sealed record DueAppeal(Guid Id, DateOnly DueOn, DateTimeOffset DueAt);
}
