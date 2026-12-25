using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Registration.Services;

/// <summary>
/// Gives the next place of a journal and registers a document in it. The counter of the journal's Kyiv year is one row that
/// the caller's transaction moves, so parallel registrations wait for each other and a refused one leaves no gap. The place
/// itself knows nothing of documents: whatever is registered takes it the same way.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (which units are organizations).</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class JournalRegistrar(OrganizationDbContext db, Catalog catalog, IAuditLogger audit, TimeProvider timeProvider)
{
    /// <summary>
    /// How many numbers another document has already are passed over: only one numbered by its type before the journal got
    /// its template may have one.
    /// </summary>
    private const int Attempts = 100;

    /// <summary>
    /// Takes the next place in the caller's transaction.
    /// </summary>
    /// <param name="journal">The journal.</param>
    /// <param name="typeCode">The code of the type of what is registered.</param>
    /// <param name="unitCode">The code of its unit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The place.</returns>
    /// <exception cref="DomainException">The index would be too long, or no free one was found.</exception>
    public async Task<RegistrationStamp> TakeAsync(RegistrationJournal journal, string typeCode, string unitCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(journal);
        var today = DeadlineRules.DayOf(timeProvider.GetUtcNow());
        var template = NumberTemplates.OfJournal(journal.IndexTemplate, journal.Code);
        if (!NumberTemplates.FitsWithAnnexes(template, typeCode, unitCode))
        {
            throw new DomainException(Texts.T("Індекс за шаблоном журналу «{0}» виходить задовгим. Зверніться до адміністратора, щоб він скоротив шаблон.", RegistrationJournalNames.Display(journal.Name, journal.IsBuiltIn)));
        }

        var (prefix, suffix) = NumberTemplates.Around(template, typeCode, unitCode, today);
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            var number = await MoveCounterAsync(journal.Id, today.Year, cancellationToken);
            var index = $"{prefix}{NumberTemplates.Write(number)}{suffix}";

            // The appeals are a register of their own: a journal of the organization's that already had the template of theirs
            // never keeps an appeal from being registered.
            var isTaken = journal.IsForAppeals
                ? await db.Appeals.AnyAsync(a => a.Index == index, cancellationToken)
                : await db.Documents.AnyAsync(d => d.RegistrationNumber == index, cancellationToken);
            if (!isTaken)
            {
                return new RegistrationStamp(journal.Id, journal.Flow, today.Year, number, index, today);
            }
        }

        throw new DomainException(Texts.T("Не вдалося підібрати вільний індекс. Зверніться до адміністратора, щоб він змінив шаблон журналу."));
    }

    /// <summary>
    /// Whether a journal takes the documents of a unit.
    /// </summary>
    /// <param name="journal">The journal with its units.</param>
    /// <param name="unitId">The unit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does.</returns>
    public async Task<bool> AcceptsAsync(RegistrationJournal journal, Guid unitId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(journal);
        if (journal.Units.Count == 0)
        {
            return true;
        }

        var hierarchy = await UnitHierarchy.LoadAsync(db, catalog, cancellationToken);
        return hierarchy.WithDescendants(journal.Units.Select(static u => u.UnitId)).Contains(unitId);
    }

    /// <summary>
    /// Registers a document with its annexes in the caller's transaction: it takes the next index of the journal, and its
    /// annexes theirs after it (they are registered with it, not by themselves). The caller saves.
    /// </summary>
    /// <param name="package">The document with its annexes, tracked or added.</param>
    /// <param name="journal">The journal.</param>
    /// <param name="facts">What the registrar wrote.</param>
    /// <param name="registrarId">Who registers it, or <see langword="null"/> when the end of its route does.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The line of the journal.</returns>
    public async Task<DocumentRegistration> RegisterAsync(DocumentPackage package, RegistrationJournal journal, RegistrationFacts facts, Guid? registrarId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(journal);
        var main = package.Main;
        main.EnsureRegistrable(journal.Flow);
        var typeCode = await db.DocumentTypes.Where(t => t.Id == main.DocumentTypeId).Select(static t => t.Code).FirstAsync(cancellationToken);
        var unitCode = await db.OrganizationUnits.Where(u => u.Id == main.OrganizationUnitId).Select(static u => u.Code).FirstAsync(cancellationToken);
        var stamp = await TakeAsync(journal, typeCode, unitCode, cancellationToken);

        // The facts are checked before the document changes: a mistake leaves it as it was.
        var line = new DocumentRegistration(main.Id, stamp, facts, registrarId, timeProvider.GetUtcNow());
        var former = main.RegistrationNumber;
        main.Register(stamp, registrarId);
        package.NumberAnnexes(former);
        db.DocumentRegistrations.Add(line);
        var details = $"{stamp.Index} «{main.Title}», журнал «{journal.Name}»";
        audit.Add(AuditActions.DocumentRegistered, nameof(Document), main.Id.ToString(), former is null ? details : $"{details}, раніше {former}");
        return line;
    }

    /// <summary>
    /// Moves the counter of a journal's year by one.
    /// </summary>
    /// <param name="journalId">The journal.</param>
    /// <param name="year">The Kyiv year.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number.</returns>
    private async Task<long> MoveCounterAsync(Guid journalId, int year, CancellationToken cancellationToken)
    {
        var taken = await db.Database
            .SqlQuery<long>($"""
                INSERT INTO registration_journal_counters (journal_id, year, last_number) VALUES ({journalId}, {year}, 1)
                ON CONFLICT (journal_id, year) DO UPDATE SET last_number = registration_journal_counters.last_number + 1
                RETURNING last_number AS "Value"
                """)
            .ToListAsync(cancellationToken);
        return taken[0];
    }
}
