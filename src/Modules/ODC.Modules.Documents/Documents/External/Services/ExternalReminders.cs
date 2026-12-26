using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.Options;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// Finds the invited people of one organization it is time to remind of a deadline and raises <see cref="ExternalSignerDeadlineDue"/>
/// for each (scoped): ahead, on the last day and once a day after it, by the settings of the participants' reminders
/// (<see cref="DeadlineOptions"/>). The mark (<see cref="ExternalDeadlineNotice"/>), the count of the letter and the event are written
/// in one save, so a server that loses the race sends nothing and a crash neither loses a reminder nor repeats it. A reminder is one
/// of the day's letters of its invitation, its author and the organization: once they are used up, it waits for the next day.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="domainEvents">Raises the events (the outbox takes them with the save).</param>
/// <param name="emails">The queue of the e-mails.</param>
/// <param name="deadlines">When to remind.</param>
/// <param name="options">The settings of the signing.</param>
/// <param name="limits">The authors' limit.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ExternalReminders(
    OrganizationDbContext db,
    DomainEvents domainEvents,
    IEmailOutbox emails,
    IOptions<DeadlineOptions> deadlines,
    IOptions<ExternalSigningOptions> options,
    IOptions<ExternalRateLimitOptions> limits,
    TimeProvider timeProvider)
{
    /// <summary>
    /// How many people one round takes; the others wait for the next one.
    /// </summary>
    private const int BatchSize = 200;

    /// <summary>
    /// Reminds whoever it is time to.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many people are reminded.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (!options.Value.Enabled || !emails.IsEnabled || TimeZoneInfo.ConvertTime(now, KyivTime.Zone).Hour < deadlines.Value.NotBeforeHour)
        {
            return 0;
        }

        var today = DeadlineRules.DayOf(now);
        var sent = await db.Set<ExternalInvitation>().AsNoTracking()
            .Where(i => i.LetterDay == today)
            .GroupBy(static i => i.InvitedById)
            .Select(static g => new { AuthorId = g.Key, Letters = g.Sum(static i => i.LettersOfDay) })
            .ToDictionaryAsync(static g => g.AuthorId, static g => g.Letters, cancellationToken);
        var room = options.Value.InvitationsPerOrganizationPerDay - sent.Values.Sum();
        if (room <= 0)
        {
            return 0;
        }

        var perAuthor = limits.Value.ExternalInvitations;
        List<Guid> spent = [.. sent.Where(s => s.Value >= perAuthor).Select(static s => s.Key)];
        var reminded = 0;
        foreach (var person in await FindAsync(now, spent, cancellationToken))
        {
            var letters = sent.GetValueOrDefault(person.AuthorId);
            if (reminded >= room || letters >= perAuthor)
            {
                continue;
            }

            if (await RemindAsync(person, now, cancellationToken))
            {
                sent[person.AuthorId] = letters + 1;
                reminded++;
            }
        }

        return reminded;
    }

    /// <summary>
    /// Finds the next people to remind.
    /// </summary>
    /// <param name="now">The moment of the round.</param>
    /// <param name="spent">The authors whose letters of the day are used up.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people, the earliest deadline first.</returns>
    private Task<List<DueInvitation>> FindAsync(DateTimeOffset now, List<Guid> spent, CancellationToken cancellationToken)
    {
        var settings = deadlines.Value;
        var today = DeadlineRules.DayOf(now);
        var startOfToday = KyivTime.StartOfDay(today);
        var endOfToday = DeadlineRules.EndOf(today);
        var horizon = DeadlineRules.EndOf(today.AddDays(settings.RemindBeforeDays));
        var most = settings.MaxOverdueNotices;
        var documents = db.Documents;
        var notices = db.Set<ExternalDeadlineNotice>();

        // Nobody is reminded on the day of a letter with a code: they have just been asked. A deadline moved today is no such reason, as
        // it is for the participants with an account, since nobody tells the invited person of it.
        var live = db.Set<ExternalInvitation>().AsNoTracking()
            .Where(i => (i.State == ExternalInvitationState.Pending || i.State == ExternalInvitationState.Identified) && i.ExpiresAt > now)
            .Where(i => i.PendingCode == null && i.LetterAt != null && i.LetterAt < startOfToday)
            .Where(i => (i.LetterDay != today || i.LettersOfDay < ExternalInvitation.MaxLettersPerDay) && !spent.Contains(i.InvitedById))
            .Where(i => documents.Any(d => d.Id == i.DocumentId && d.Status == DocumentStatus.InSigning && d.SubmittedAt == i.SentAt));
        return db.Set<InvitedSigner>().AsNoTracking()
            .Where(s => s.Status == SignerStatus.Pending && s.DueAt != null && s.DueAt <= horizon)
            .Where(s => !notices.Any(n => n.InvitedSignerId == s.Id && n.Day == today))
            .Where(s => (s.DueAt < now && notices.Count(n => n.InvitedSignerId == s.Id && n.DueAt == s.DueAt && n.Kind == DeadlineNoticeKind.Overdue) < most)
                || (s.DueAt >= now && (s.DueAt <= endOfToday || !notices.Any(n => n.InvitedSignerId == s.Id && n.DueAt == s.DueAt && n.Kind == DeadlineNoticeKind.Ahead))))
            .Join(live, static s => s.Id, static i => i.InvitedSignerId, static (s, i) => new { SignerId = s.Id, i.Id, i.InvitedById, s.DueAt })
            .OrderBy(static p => p.DueAt)
            .ThenBy(static p => p.Id)
            .Take(BatchSize)
            .Select(static p => new DueInvitation(p.SignerId, p.Id, p.InvitedById, p.DueAt!.Value))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Marks one person, counts the letter and raises its event, in one save.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="now">The moment of the round.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they are reminded: not when another server was first or the invitation changed.</returns>
    private async Task<bool> RemindAsync(DueInvitation person, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var today = DeadlineRules.DayOf(now);
        var invitation = await db.Set<ExternalInvitation>().FirstOrDefaultAsync(i => i.Id == person.InvitationId, cancellationToken);
        if (invitation is not { IsLive: true, PendingCode: null } || !invitation.MaySend(today))
        {
            db.DiscardChanges();
            return false;
        }

        var kind = person.DueAt <= DeadlineRules.EndOf(today) ? DeadlineNoticeKind.DueDay : DeadlineNoticeKind.Ahead;
        if (person.DueAt < now)
        {
            kind = DeadlineNoticeKind.Overdue;
        }

        db.Set<ExternalDeadlineNotice>().Add(new ExternalDeadlineNotice(person.SignerId, person.DueAt, today, kind));
        invitation.CountReminder(today);
        domainEvents.Raise(new ExternalSignerDeadlineDue(invitation.DocumentId, invitation.Id, person.DueAt, today));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsRace(exception) || DatabaseErrors.IsForeignKeyViolation(exception))
        {
            // Another server was first, the person is at work with the invitation, or the author changed the route: the next round looks again.
            return false;
        }
        finally
        {
            db.DiscardChanges();
        }
    }

    /// <summary>
    /// An invited person to remind.
    /// </summary>
    /// <param name="SignerId">Their place on the route.</param>
    /// <param name="InvitationId">Their invitation.</param>
    /// <param name="AuthorId">Whose letters it counts among.</param>
    /// <param name="DueAt">The deadline.</param>
    private sealed record DueInvitation(Guid SignerId, Guid InvitationId, Guid AuthorId, DateTimeOffset DueAt);
}
