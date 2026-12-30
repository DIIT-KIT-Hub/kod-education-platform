using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Options;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Documents.Contracts.Services;

/// <summary>
/// Keeps the terms of the contracts of one organization going (scoped; <c>DeadlineReminderService</c> runs it): prolongs those
/// that go on by themselves, and reminds of the others some days before the end (<see cref="ContractOptions.RemindDays"/>)
/// and once it has passed. Of the last day to refuse a prolongation it reminds as many days ahead, on that day, and later too
/// when no round ran on it, as long as the contract has not gone on (review R9-E03). Every reminder is sent once: its mark
/// (<see cref="ContractNotice"/>) and its event are one save.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="options">How many days ahead to remind.</param>
/// <param name="deadlines">From which hour to remind.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ContractReminders(OrganizationDbContext db, IAuditLogger audit, IOptions<ContractOptions> options, IOptions<DeadlineOptions> deadlines, TimeProvider timeProvider)
{
    /// <summary>
    /// The most contracts of one step of a run; what is left waits for the next one.
    /// </summary>
    private const int MaxContracts = 500;

    /// <summary>
    /// How many days an end is told of late: a contract signed long after its end, or a cabinet that begins to keep
    /// contracts, sends no reminders of the past.
    /// </summary>
    private const int LateDays = 30;

    /// <summary>
    /// Prolongs and reminds.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many contracts were reminded of.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var today = DeadlineRules.DayOf(now);
        await ProlongAsync(today, now, cancellationToken);
        if (TimeZoneInfo.ConvertTime(now, KyivTime.Zone).Hour < deadlines.Value.NotBeforeHour)
        {
            return 0;
        }

        // Only the closest reminder reached is sent: a contract with 20 days left gets that of 30 days, not that of 60 too.
        var reminded = 0;
        var from = today;
        foreach (var days in options.Value.GetReminders())
        {
            var first = from;
            var last = today.AddDays(days);
            var ending = InForce().Where(t => t.Prolongation == ContractProlongation.None && t.EndsOn >= first && t.EndsOn <= last);
            reminded += await RemindAsync(ending, ContractNoticeKind.Expiring, days, cancellationToken);
            var ahead = InForce().Where(t => t.Prolongation == ContractProlongation.Automatic && t.NoticeOn > today && t.NoticeOn >= first && t.NoticeOn <= last);
            reminded += await RemindAsync(ahead, ContractNoticeKind.NoticeDeadline, days, cancellationToken);
            from = last.AddDays(1);
        }

        var refusable = InForce().Where(t => t.Prolongation == ContractProlongation.Automatic && t.NoticeOn <= today && t.EndsOn >= today);
        reminded += await RemindAsync(refusable, ContractNoticeKind.NoticeDeadline, 0, cancellationToken);

        var earliest = today.AddDays(-LateDays);
        var ended = InForce().Where(t => t.Prolongation == ContractProlongation.None && t.EndsOn < today && t.EndsOn >= earliest);
        return reminded + await RemindAsync(ended, ContractNoticeKind.Expired, 0, cancellationToken);
    }

    /// <summary>
    /// The contracts in force: completed, not closed, of a type that is still a contract.
    /// </summary>
    /// <returns>The cards.</returns>
    private IQueryable<ContractTerms> InForce() => ContractStates.InForce(db.ContractTerms).Where(static t => t.Document!.DocumentType!.IsContract && t.Document.PackageId == null);

    /// <summary>
    /// Moves the end of the contracts that are prolonged by themselves and whose term is over. The system does it, so the
    /// change names nobody.
    /// </summary>
    /// <param name="today">The current Kyiv day.</param>
    /// <param name="now">The moment of the run.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task ProlongAsync(DateOnly today, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var over = await InForce()
            .Where(t => t.Prolongation == ContractProlongation.Automatic && t.EndsOn < today)
            .OrderBy(static t => t.EndsOn)
            .Select(static t => new { t.Id, t.Document!.RegistrationNumber })
            .Take(MaxContracts)
            .ToListAsync(cancellationToken);
        foreach (var contract in over)
        {
            var terms = await db.ContractTerms.FirstOrDefaultAsync(t => t.Id == contract.Id, cancellationToken);
            var changes = terms?.RollOver(today, now);
            if (changes is not { Count: > 0 })
            {
                continue;
            }

            db.ContractTermChanges.AddRange(changes);
            audit.Add(AuditActions.ContractTermsChanged, nameof(Document), terms!.DocumentId.ToString(), contract.RegistrationNumber);
            _ = await SaveAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Reminds of the contracts that were not reminded of yet.
    /// </summary>
    /// <param name="contracts">The contracts it is time to remind of.</param>
    /// <param name="kind">What about.</param>
    /// <param name="days">How many days ahead.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many this server reminded of.</returns>
    private async Task<int> RemindAsync(IQueryable<ContractTerms> contracts, ContractNoticeKind kind, int days, CancellationToken cancellationToken)
    {
        var notices = db.ContractNotices;
        var isNotice = kind == ContractNoticeKind.NoticeDeadline;
        var due = await contracts
            .Where(t => !notices.Any(n => n.ContractId == t.Id && n.Kind == kind && n.Days == days && n.Day == (isNotice ? t.NoticeOn : t.EndsOn)))
            .OrderBy(static t => t.EndsOn)
            .ThenBy(static t => t.Id)
            .Select(static t => t.Id)
            .Take(MaxContracts)
            .ToListAsync(cancellationToken);
        var reminded = 0;
        foreach (var id in due)
        {
            // Read again, as it is now: a contract closed or changed meanwhile is the next round's.
            var terms = await db.ContractTerms.FirstOrDefaultAsync(t => t.Id == id && t.Closure == null, cancellationToken);
            if (terms is null || (isNotice ? terms.NoticeOn : terms.EndsOn) is not { } day)
            {
                continue;
            }

            db.ContractNotices.Add(terms.Remind(kind, day, days));
            if (await SaveAsync(cancellationToken))
            {
                reminded++;
            }
        }

        return reminded;
    }

    /// <summary>
    /// Saves one contract's step.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether this server did it: not when another one, or a person changing the contract, was first.</returns>
    private async Task<bool> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsRace(exception))
        {
            db.DiscardChanges();
            audit.Discard();
            return false;
        }
    }
}
