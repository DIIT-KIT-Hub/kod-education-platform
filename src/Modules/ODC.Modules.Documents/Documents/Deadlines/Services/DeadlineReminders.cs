using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Documents.Documents.Deadlines.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Documents.Deadlines.Services;

/// <summary>
/// Finds the participants of one organization it is time to remind of a deadline and raises
/// <see cref="DocumentDeadlineDue"/> for their documents (scoped). A participant is reminded some days ahead, on the last
/// day, and once a day after it, at most so many times. The marks of the reminders (<see cref="DocumentDeadlineNotice"/>)
/// and the event are written in one save: a server that loses the race for a mark sends nothing, and a crash neither loses
/// a reminder nor repeats it. A document with annexes is one task: its participants are reminded of the main document, once.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="domainEvents">Raises the events (the outbox takes them with the save).</param>
/// <param name="options">When to remind.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DeadlineReminders(OrganizationDbContext db, DomainEvents domainEvents, IOptions<DeadlineOptions> options, TimeProvider timeProvider)
{
    /// <summary>
    /// How many participants are read at once.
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
    /// <returns>How many participants are reminded.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (TimeZoneInfo.ConvertTime(now, KyivTime.Zone).Hour < options.Value.NotBeforeHour)
        {
            return 0;
        }

        var reminded = 0;
        for (var batch = 0; batch < MaxBatches; batch++)
        {
            // Whoever was marked, by this server or another one, is not found again: every batch brings new people.
            var due = await FindAsync(now, cancellationToken);
            foreach (var document in due.GroupBy(static d => d.DocumentId))
            {
                reminded += await RemindAsync(document.Key, [.. document], now, cancellationToken);
            }

            if (due.Count < BatchSize)
            {
                break;
            }
        }

        return reminded;
    }

    /// <summary>
    /// Finds the next participants to remind.
    /// </summary>
    /// <param name="now">The moment of the round.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The participants, the earliest deadline first.</returns>
    private Task<List<DueParticipant>> FindAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var today = DeadlineRules.DayOf(now);
        var startOfToday = KyivTime.StartOfDay(today);
        var endOfToday = DeadlineRules.EndOf(today);
        var horizon = DeadlineRules.EndOf(today.AddDays(settings.RemindBeforeDays));
        var most = settings.MaxOverdueNotices;
        var documents = db.Documents;
        var notices = db.DocumentDeadlineNotices;
        var changes = db.DocumentDeadlineChanges;

        // Nobody is reminded on the day the document reached them or its deadline was moved: they have just been told.
        return db.DocumentSigners.AsNoTracking()
            .Where(s => s.Status == SignerStatus.Pending && s.DueAt != null && s.DueAt <= horizon)
            .Where(s => documents.Any(d => d.Id == s.DocumentId && d.Status == DocumentStatus.InSigning))
            .Where(s => !notices.Any(n => n.SignerId == s.Id && n.DueAt == s.DueAt && n.Day == today))
            .Where(s => (s.DueAt < now && notices.Count(n => n.SignerId == s.Id && n.DueAt == s.DueAt && n.Kind == DeadlineNoticeKind.Overdue) < most)
                || (s.DueAt >= now
                    && (s.WaitingSince == null || s.WaitingSince < startOfToday)
                    && !changes.Any(c => c.DocumentId == s.DocumentId && c.ChangedAt >= startOfToday)
                    && (s.DueAt <= endOfToday || !notices.Any(n => n.SignerId == s.Id && n.DueAt == s.DueAt && n.Kind == DeadlineNoticeKind.Ahead))))
            .Select(s => new { s.Id, DocumentId = documents.Where(d => d.Id == s.DocumentId).Select(static d => d.PackageId ?? d.Id).First(), s.UserId, s.DueAt })
            .OrderBy(static s => s.DueAt)
            .ThenBy(static s => s.DocumentId)
            .ThenBy(static s => s.Id)
            .Take(BatchSize)
            .Select(static s => new DueParticipant(s.Id, s.DocumentId, s.UserId, s.DueAt!.Value))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Marks the participants of one document (with its annexes) and raises its event, in one save.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="participants">The participants.</param>
    /// <param name="now">The moment of the round.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many are reminded: none when another server was first.</returns>
    private async Task<int> RemindAsync(Guid documentId, IReadOnlyList<DueParticipant> participants, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var today = DeadlineRules.DayOf(now);
        var endOfToday = DeadlineRules.EndOf(today);
        foreach (var participant in participants)
        {
            var kind = participant.DueAt <= endOfToday ? DeadlineNoticeKind.DueDay : DeadlineNoticeKind.Ahead;
            if (participant.DueAt < now)
            {
                kind = DeadlineNoticeKind.Overdue;
            }

            db.DocumentDeadlineNotices.Add(new DocumentDeadlineNotice(participant.SignerId, participant.DueAt, today, kind));
        }

        List<Guid> soon = [.. participants.Where(p => p.DueAt >= now).Select(static p => p.UserId).Distinct()];
        List<Guid> overdue = [.. participants.Where(p => p.DueAt < now).Select(static p => p.UserId).Distinct()];
        domainEvents.Raise(new DocumentDeadlineDue(documentId, soon, overdue));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return soon.Count + overdue.Count;
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsRace(exception) || DatabaseErrors.IsForeignKeyViolation(exception))
        {
            // Another server reminded one of them first, or the author changed the route: the next batch reads who is left.
            db.DiscardChanges();
            return 0;
        }
    }
}
