using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Services;
using ODC.Modules.Documents.Substitution.Domain;
using ODC.Modules.Documents.Substitution.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;

namespace ODC.Modules.Documents.Substitution.Services;

/// <summary>
/// What time alone changes on the routes of one organization (scoped): an absence that begins gives its documents to the
/// substitute, one that ends takes the requests back, and a position or a group somebody joined since fills the step that
/// waited for it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="domainEvents">Raises the events (the outbox takes them with the save).</param>
/// <param name="addressing">Finds the people of the steps.</param>
/// <param name="registration">Saves a route that went on; a document whose route ended so gets the number it waited for.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RouteUpkeep(
    OrganizationDbContext db,
    DomainEvents domainEvents,
    RouteAddressing addressing,
    RegistrationCompletion registration,
    IAuditLogger audit,
    TimeProvider timeProvider)
{
    /// <summary>
    /// How many absences and how many documents one round takes; the rest waits for the next one.
    /// </summary>
    internal const int BatchSize = 200;

    /// <summary>
    /// Does what is due.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many absences and documents changed.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
        => await AnnounceAsync(cancellationToken) + await FillAsync(cancellationToken);

    /// <summary>
    /// Locks an absence until the end of the transaction: whoever changes what was told of it — a round of any server, the
    /// person who ends it — does so one after another, and reads the absence only once it is locked.
    /// </summary>
    /// <param name="id">The absence.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the absence is locked.</returns>
    public Task LockAsync(Guid id, CancellationToken cancellationToken)
        => db.Database.ExecuteSqlAsync($"SELECT 1 FROM member_absences WHERE id = {id} FOR NO KEY UPDATE", cancellationToken);

    /// <summary>
    /// Announces the documents that wait for the person of an absence, so that their substitute is told of them, or no
    /// longer asked. The caller saves; it holds the lock of an absence that exists already (<see cref="LockAsync"/>).
    /// </summary>
    /// <param name="absence">The absence, begun or over.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task MarkAsync(MemberAbsence absence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(absence);
        var now = timeProvider.GetUtcNow();
        var today = DeadlineRules.DayOf(now);
        var isOver = absence.EndedAt is not null || absence.EndsOn < today;
        if (!isOver && (absence.StartsOn > today || absence.AnnouncedAt is not null))
        {
            return;
        }

        // An absence called off before it began told nobody anything.
        if (!isOver || absence.AnnouncedAt is not null)
        {
            var member = absence.MemberId;
            var documents = db.Documents;

            // A document with annexes is one task, told of by its main document.
            var waiting = await ActiveAbsences.AwaitedSteps(db)
                .Where(s => s.UserId == member)
                .Join(documents, static s => s.DocumentId, static d => d.Id, static (_, d) => new { DocumentId = d.PackageId ?? d.Id, d.AuthorId })
                .Distinct()
                .ToListAsync(cancellationToken);
            foreach (var document in waiting)
            {
                domainEvents.Raise(new DocumentSigningProgressed(document.DocumentId, document.AuthorId, DocumentProgressStep.HandedOver));
            }
        }

        if (isOver)
        {
            absence.MarkSettled(now);
        }
        else
        {
            absence.MarkAnnounced(now);
        }
    }

    /// <summary>
    /// Announces the absences that began or ended since the last round.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many this round announced.</returns>
    private async Task<int> AnnounceAsync(CancellationToken cancellationToken)
    {
        var today = DeadlineRules.DayOf(timeProvider.GetUtcNow());
        var due = await db.MemberAbsences.AsNoTracking()
            .Where(a => a.SettledAt == null && a.StartsOn <= today && (a.AnnouncedAt == null || a.EndedAt != null || a.EndsOn < today))
            .OrderBy(static a => a.StartsOn)
            .ThenBy(static a => a.Id)
            .Select(static a => a.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        var announced = 0;
        foreach (var id in due)
        {
            if (await AnnounceOneAsync(id, cancellationToken))
            {
                announced++;
            }
        }

        return announced;
    }

    /// <summary>
    /// Announces one absence. Safe on several servers: an absence has no row version, so its row is locked first and read
    /// again under the lock. A round that waited for another one finds the absence marked and tells nobody again, and the
    /// events are written into the outbox by the transaction that marks it.
    /// </summary>
    /// <param name="id">The absence.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether this round changed it.</returns>
    private Task<bool> AnnounceOneAsync(Guid id, CancellationToken cancellationToken)
        => ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                await LockAsync(id, ct);
                var absence = await db.MemberAbsences.FirstOrDefaultAsync(a => a.Id == id && a.SettledAt == null, ct);
                if (absence is null)
                {
                    return false;
                }

                await MarkAsync(absence, ct);
                return await db.SaveChangesAsync(ct) > 0;
            },
            cancellationToken);

    /// <summary>
    /// Looks again for the people of the steps that wait for them.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many documents went on.</returns>
    private async Task<int> FillAsync(CancellationToken cancellationToken)
    {
        var documents = db.Documents;
        var unfilled = db.DocumentRouteAddresses.AsNoTracking().Where(static a => a.UnfilledSince != null && a.ResolvedAt == null);
        var waiting = await documents.AsNoTracking()
            .Where(d => d.Status == DocumentStatus.InSigning && unfilled.Any(a => a.DocumentId == d.Id))
            .Select(static d => d.PackageId ?? d.Id)
            .Distinct()

            // Any of them, so that steps nobody will ever fill do not keep the others from their turn.
            .OrderBy(static _ => EF.Functions.Random())
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        var filled = 0;
        foreach (var id in waiting)
        {
            var package = await DocumentPackages.ReadAsync(db, db.Documents.Include(static d => d.Signers), id, cancellationToken);
            if (package is null || !await addressing.OpenAsync(package, timeProvider.GetUtcNow(), cancellationToken))
            {
                db.DiscardChanges();
                continue;
            }

            package.Main.AnnounceHandover(package.Main.AuthorId);
            try
            {
                await registration.SaveAsync(package, cancellationToken);
                filled++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Somebody changed the document at the same moment, or another server filled the step: the next round looks again.
                db.DiscardChanges();
                audit.Discard();
            }
        }

        return filled;
    }
}
