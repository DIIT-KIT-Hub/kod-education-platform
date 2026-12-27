using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Options;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Documents.Documents.Deadlines.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// Finds the appeals of one organization it is time to remind of (scoped). Of the answer: once some days ahead
/// (<see cref="AppealOptions.RemindBeforeDays"/>), on the last day and, when nobody works then, on the last working day before
/// it, then once a day as often as the deadlines of documents are (<see cref="DeadlineOptions"/>). Of the shorter deadlines
/// (<see cref="AppealDueSubject"/>): the return, the first look and the notice of an extension. The mark and the event are one
/// save, so neither a second server nor a crash repeats or loses a reminder. An appeal registered today is reminded of only when
/// its answer is late already, or when it is the last day of a shorter deadline or that has passed.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="domainEvents">Raises the events (the outbox takes them with the save).</param>
/// <param name="answers">Settles the appeals whose answer is signed first.</param>
/// <param name="calendars">Reads the working days.</param>
/// <param name="options">How early to remind.</param>
/// <param name="deadlines">When in the day and how often.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealReminders(
    OrganizationDbContext db,
    DomainEvents domainEvents,
    AppealAnswers answers,
    WorkCalendars calendars,
    IOptions<AppealOptions> options,
    IOptions<DeadlineOptions> deadlines,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The most appeals of one round about one deadline; the next one takes the rest.
    /// </summary>
    private const int BatchSize = 500;

    /// <summary>
    /// Reminds of whatever it is time to.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many reminders there are.</returns>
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
        var day = DayOf(now, await calendars.GetAsync(cancellationToken));
        List<DueAppeal> due =
        [
            .. await FindAnswersAsync(day, cancellationToken),
            .. await FindNoticesAsync(day, cancellationToken),
            .. await FindReturnsAsync(AppealReturnReason.Improper, day, cancellationToken),
            .. await FindReturnsAsync(AppealReturnReason.MissingData, day, cancellationToken),
            .. await FindFirstReviewsAsync(day, cancellationToken),
        ];
        var reminded = 0;
        foreach (var appeal in due)
        {
            if (await RemindAsync(appeal, day.Today, cancellationToken))
            {
                reminded++;
            }
        }

        return reminded;
    }

    /// <summary>
    /// What a reminder of a deadline says today.
    /// </summary>
    /// <param name="dueOn">The deadline.</param>
    /// <param name="day">Today.</param>
    /// <returns>The kind.</returns>
    private static DeadlineNoticeKind KindOf(DateOnly dueOn, ReminderDay day)
    {
        if (dueOn < day.Today)
        {
            return DeadlineNoticeKind.Overdue;
        }

        return dueOn <= day.Closing ? DeadlineNoticeKind.DueDay : DeadlineNoticeKind.Ahead;
    }

    /// <summary>
    /// Today by the working days.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <param name="calendar">The working days.</param>
    /// <returns>Today.</returns>
    private static ReminderDay DayOf(DateTimeOffset now, WorkCalendar calendar)
    {
        var today = DeadlineRules.DayOf(now);
        if (!calendar.IsWorking(today))
        {
            return new ReminderDay(now, today, today, today, KyivTime.StartOfDay(today));
        }

        var next = calendar.After(today, 1);
        return new ReminderDay(now, today, next.AddDays(-1), calendar.After(next, 1).AddDays(-1), KyivTime.StartOfDay(today));
    }

    /// <summary>
    /// The appeals that wait for an answer.
    /// </summary>
    /// <returns>The appeals.</returns>
    private IQueryable<Appeal> Open()
        => db.Appeals.AsNoTracking().Where(static a => a.State == AppealState.Registered || a.State == AppealState.InWork || a.State == AppealState.Extended);

    /// <summary>
    /// The requests whose person is to be told of an extension by today or by the next working day: ordinary ones, not extended
    /// yet. One registered before the cabinet kept that day has it as its deadline.
    /// </summary>
    /// <param name="day">Today.</param>
    /// <returns>The requests.</returns>
    private IQueryable<Appeal> WaitingForNotice(ReminderDay day)
    {
        var (today, closing, limit, startOfToday) = (day.Today, day.Closing, day.Limit, day.StartsAt);
        return Open()
            .Where(static a => a.Kind == AppealKind.InformationRequest && !a.IsUrgent && a.InformedOn == null)
            .Where(a => (a.ExtensionNoticeBy ?? a.DueOn) >= today
                && (a.ExtensionNoticeBy ?? a.DueOn) <= limit
                && ((a.ExtensionNoticeBy ?? a.DueOn) <= closing || a.RegisteredAt < startOfToday));
    }

    /// <summary>
    /// Finds the appeals whose answer it is time to remind of. Of a request that is reminded of the notice today only the
    /// notice is: its text names both.
    /// </summary>
    /// <param name="day">Today.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The appeals, the earliest deadline first.</returns>
    private async Task<List<DueAppeal>> FindAnswersAsync(ReminderDay day, CancellationToken cancellationToken)
    {
        var (now, today, closing, startOfToday) = (day.Now, day.Today, day.Closing, day.StartsAt);
        var ahead = today.AddDays(options.Value.RemindBeforeDays);
        var horizon = ahead > closing ? ahead : closing;
        var most = deadlines.Value.MaxOverdueNotices;
        var notices = db.AppealNotices.Where(static n => n.Subject == AppealDueSubject.Answer);
        var waiting = WaitingForNotice(day).Select(static a => a.Id);
        var found = await Open()
            .Where(a => a.DueOn <= horizon && !waiting.Contains(a.Id))
            .Where(a => !notices.Any(n => n.AppealId == a.Id && n.DueOn == a.DueOn && n.Day == today))
            .Where(a => (a.DueAt < now && notices.Count(n => n.AppealId == a.Id && n.DueOn == a.DueOn && n.Kind == DeadlineNoticeKind.Overdue) < most)
                || (a.DueAt >= now
                    && a.RegisteredAt < startOfToday
                    && (a.DueOn <= closing || !notices.Any(n => n.AppealId == a.Id && n.DueOn == a.DueOn && (n.Kind == DeadlineNoticeKind.Ahead || n.Kind == DeadlineNoticeKind.DueDay)))))
            .OrderBy(static a => a.DueAt)
            .ThenBy(static a => a.Id)
            .Take(BatchSize)
            .Select(static a => new { a.Id, a.DueOn, a.DueAt })
            .ToListAsync(cancellationToken);

        // An urgent request may be late on its very day.
        return found.ConvertAll(a => new DueAppeal(a.Id, AppealDueSubject.Answer, a.DueOn, a.DueAt < now ? DeadlineNoticeKind.Overdue : KindOf(a.DueOn, day)));
    }

    /// <summary>
    /// Finds the appeals it is time to return: on the working day before the last one, on the last working day, then daily up to
    /// the limit.
    /// </summary>
    /// <param name="reason">Why they are to be returned.</param>
    /// <param name="day">Today.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The appeals, the earliest deadline first.</returns>
    private async Task<List<DueAppeal>> FindReturnsAsync(AppealReturnReason reason, ReminderDay day, CancellationToken cancellationToken)
    {
        // The database compares the day of the receipt, so every bound goes back by the days of the return.
        var days = AppealDeadlines.ReturnDaysOf(reason);
        var (today, startOfToday) = (day.Today, day.StartsAt);
        var (first, closing, limit) = (today.AddDays(-days), day.Closing.AddDays(-days), day.Limit.AddDays(-days));
        var most = deadlines.Value.MaxOverdueNotices;
        var notices = db.AppealNotices.Where(static n => n.Subject == AppealDueSubject.Return);
        var found = await Open()
            .Where(a => a.ReturnPlanned == reason && a.ReceivedOn <= limit)
            .Where(a => !notices.Any(n => n.AppealId == a.Id && n.Day == today))
            .Where(a => (a.ReceivedOn < first && notices.Count(n => n.AppealId == a.Id && n.Kind == DeadlineNoticeKind.Overdue) < most)
                || (a.ReceivedOn >= first && (a.ReceivedOn <= closing || a.RegisteredAt < startOfToday)))
            .OrderBy(static a => a.ReceivedOn)
            .ThenBy(static a => a.Id)
            .Take(BatchSize)
            .Select(static a => new { a.Id, a.ReceivedOn })
            .ToListAsync(cancellationToken);
        return found.ConvertAll(a =>
        {
            var dueOn = AppealDeadlines.ReturnBy(reason, a.ReceivedOn);
            return new DueAppeal(a.Id, AppealDueSubject.Return, dueOn, KindOf(dueOn, day));
        });
    }

    /// <summary>
    /// Finds the appeals nobody was given yet whose first five days end: the last ones to send an appeal on, or to return it for
    /// want of data, in time. Each is reminded of once, and one entered after those days on the day it is entered.
    /// </summary>
    /// <param name="day">Today.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The appeals, the earliest deadline first.</returns>
    private async Task<List<DueAppeal>> FindFirstReviewsAsync(ReminderDay day, CancellationToken cancellationToken)
    {
        var (first, closing) = (day.Today.AddDays(-AppealDeadlines.RedirectDays), day.Closing.AddDays(-AppealDeadlines.RedirectDays));

        // An appeal entered in the evening is reminded of the next morning.
        var yesterday = day.Today.AddDays(-1);
        var notices = db.AppealNotices.Where(static n => n.Subject == AppealDueSubject.FirstReview);
        var found = await db.Appeals.AsNoTracking()
            .Where(a => a.State == AppealState.Registered && a.Kind != AppealKind.InformationRequest && a.ReturnPlanned == null)
            .Where(a => a.ReceivedOn <= closing && (a.ReceivedOn >= first || a.RegisteredOn >= yesterday))
            .Where(a => !notices.Any(n => n.AppealId == a.Id))
            .OrderBy(static a => a.ReceivedOn)
            .ThenBy(static a => a.Id)
            .Take(BatchSize)
            .Select(static a => new { a.Id, a.ReceivedOn })
            .ToListAsync(cancellationToken);
        return found.ConvertAll(a =>
        {
            var dueOn = a.ReceivedOn.AddDays(AppealDeadlines.RedirectDays);
            return new DueAppeal(a.Id, AppealDueSubject.FirstReview, dueOn, KindOf(dueOn, day));
        });
    }

    /// <summary>
    /// Finds the requests whose person is still to be told of an extension: on the working day before the last one and on it.
    /// </summary>
    /// <param name="day">Today.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The requests.</returns>
    private async Task<List<DueAppeal>> FindNoticesAsync(ReminderDay day, CancellationToken cancellationToken)
    {
        var today = day.Today;
        var notices = db.AppealNotices.Where(static n => n.Subject == AppealDueSubject.ExtensionNotice);
        var found = await WaitingForNotice(day)
            .Where(a => !notices.Any(n => n.AppealId == a.Id && n.Day == today))
            .OrderBy(static a => a.DueAt)
            .ThenBy(static a => a.Id)
            .Take(BatchSize)
            .Select(static a => new { a.Id, DueOn = a.ExtensionNoticeBy ?? a.DueOn })
            .ToListAsync(cancellationToken);
        return found.ConvertAll(a => new DueAppeal(a.Id, AppealDueSubject.ExtensionNotice, a.DueOn, KindOf(a.DueOn, day)));
    }

    /// <summary>
    /// Marks an appeal and raises its event, in one save.
    /// </summary>
    /// <param name="appeal">The appeal.</param>
    /// <param name="today">Today.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it is reminded of: not when another server was first.</returns>
    private async Task<bool> RemindAsync(DueAppeal appeal, DateOnly today, CancellationToken cancellationToken)
    {
        db.AppealNotices.Add(new AppealNotice(appeal.Id, appeal.Subject, appeal.DueOn, today, appeal.Kind));
        domainEvents.Raise(new AppealDue(appeal.Id, appeal.Subject));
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
    /// Today by the working days: which deadlines it is the last working day of, and which the working day before that.
    /// </summary>
    /// <param name="Now">The moment.</param>
    /// <param name="Today">The Kyiv day.</param>
    /// <param name="Closing">The last day whose last working day is today: the day before the next working one, or today itself.</param>
    /// <param name="Limit">The last day whose last working day is the next one; today itself on a day nobody works.</param>
    /// <param name="StartsAt">The moment the day began.</param>
    private sealed record ReminderDay(DateTimeOffset Now, DateOnly Today, DateOnly Closing, DateOnly Limit, DateTimeOffset StartsAt);

    /// <summary>
    /// An appeal it is time to remind of.
    /// </summary>
    /// <param name="Id">The appeal.</param>
    /// <param name="Subject">Which of its deadlines.</param>
    /// <param name="DueOn">The Kyiv day of that deadline.</param>
    /// <param name="Kind">What the reminder says.</param>
    private sealed record DueAppeal(Guid Id, AppealDueSubject Subject, DateOnly DueOn, DeadlineNoticeKind Kind);
}
