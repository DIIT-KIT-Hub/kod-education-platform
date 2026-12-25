using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// Reminds the people of the open rounds of one organization of the due day, by the settings of the deadlines
/// (<see cref="DeadlineOptions"/>): ahead, on the last day, and once a day after it up to a limit. A round is reminded whole:
/// one mark (<see cref="AcquaintanceNotice"/>) and one event in one save, however many people it has.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="options">When to remind.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AcquaintanceReminders(OrganizationDbContext db, IOptions<DeadlineOptions> options, TimeProvider timeProvider)
{
    /// <summary>
    /// The most rounds of one run; what is left waits for the next one.
    /// </summary>
    private const int MaxRounds = 500;

    /// <summary>
    /// Reminds of the rounds it is time to.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many rounds were reminded of.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (TimeZoneInfo.ConvertTime(now, KyivTime.Zone).Hour < options.Value.NotBeforeHour)
        {
            return 0;
        }

        var reminded = 0;
        foreach (var roundId in await FindAsync(now, cancellationToken))
        {
            if (await RemindAsync(roundId, now, cancellationToken))
            {
                reminded++;
            }
        }

        return reminded;
    }

    /// <summary>
    /// Finds the rounds to remind of.
    /// </summary>
    /// <param name="now">The moment of the run.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rounds, the earliest due day first.</returns>
    private Task<List<Guid>> FindAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var today = DeadlineRules.DayOf(now);
        var startOfToday = KyivTime.StartOfDay(today);
        var endOfToday = DeadlineRules.EndOf(today);
        var horizon = DeadlineRules.EndOf(today.AddDays(settings.RemindBeforeDays));
        var most = settings.MaxOverdueNotices;
        var entries = db.AcquaintanceEntries;
        var notices = db.AcquaintanceNotices;
        var documents = db.Documents;

        // Whoever was added today has just been told; an archived or annulled document asks nobody.
        return db.AcquaintanceRounds.AsNoTracking()
            .Where(r => r.State == AcquaintanceRoundState.Open && r.CompletedAt == null && r.DueAt != null && r.DueAt <= horizon)
            .Where(r => documents.Any(d => d.Id == r.DocumentId && d.Status != DocumentStatus.Archived && d.Status != DocumentStatus.Annulled))
            .Where(r => entries.Any(e => e.RoundId == r.Id && e.State == AcquaintanceEntryState.Pending && e.AddedAt < startOfToday))
            .Where(r => !notices.Any(n => n.RoundId == r.Id && n.Day == today))
            .Where(r => (r.DueAt < now && notices.Count(n => n.RoundId == r.Id && n.Kind == AcquaintanceNoticeKind.Overdue) < most)
                || (r.DueAt >= now && (r.DueAt <= endOfToday || !notices.Any(n => n.RoundId == r.Id && n.Kind == AcquaintanceNoticeKind.Ahead))))
            .OrderBy(static r => r.DueAt)
            .ThenBy(static r => r.Id)
            .Select(static r => r.Id)
            .Take(MaxRounds)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Marks a round reminded and tells of it, in one save.
    /// </summary>
    /// <param name="roundId">The round.</param>
    /// <param name="now">The moment of the run.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether this server did it: not when another one, or the keeper of the round, was first.</returns>
    private async Task<bool> RemindAsync(Guid roundId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var round = await db.AcquaintanceRounds.FirstOrDefaultAsync(r => r.Id == roundId && r.State == AcquaintanceRoundState.Open, cancellationToken);
        if (round is null)
        {
            return false;
        }

        var today = DeadlineRules.DayOf(now);
        var kind = round.DueAt <= DeadlineRules.EndOf(today) ? AcquaintanceNoticeKind.DueDay : AcquaintanceNoticeKind.Ahead;
        if (round.DueAt < now)
        {
            kind = AcquaintanceNoticeKind.Overdue;
        }

        db.AcquaintanceNotices.Add(round.Remind(kind, KyivTime.StartOfDay(today), now));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsRace(exception))
        {
            db.DiscardChanges();
            return false;
        }
    }
}
