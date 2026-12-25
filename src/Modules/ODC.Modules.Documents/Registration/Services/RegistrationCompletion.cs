using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Documents.Annulment.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Registration.Services;

/// <summary>
/// Saves a change of a document that may leave it without a number it should have: one whose route has just ended is
/// registered in the journal of its type in the very save that ends the route, and one whose type gives numbers at once gets
/// its own. Everything else is saved as it is. A journal that cannot take the document never stops a signature: the document
/// then waits for a registrar. An act of annulment whose route has ended annuls its document, or leaves it in force, in the same
/// save (<see cref="AnnulmentOutcome"/>).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="registrar">Registers the document.</param>
/// <param name="numbers">The numbers of the types.</param>
/// <param name="annulment">What the end of an act of annulment means for its document.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class RegistrationCompletion(OrganizationDbContext db, JournalRegistrar registrar, IDocumentNumberGenerator numbers, AnnulmentOutcome annulment, ILogger<RegistrationCompletion> logger)
{
    /// <summary>
    /// Saves the change.
    /// </summary>
    /// <param name="package">The changed document with its annexes (tracked).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="DbUpdateConcurrencyException">
    /// Another request changed the document or took its number first: the caller decides again on the document read anew.
    /// </exception>
    public async Task SaveAsync(DocumentPackage package, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        await annulment.SettleAsync(package, cancellationToken);
        var main = package.Main;
        if (main.RegistrationNumber is not null || main.Flow == DocumentFlow.Incoming)
        {
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var type = await db.DocumentTypes.AsNoTracking().FirstAsync(t => t.Id == main.DocumentTypeId, cancellationToken);
        var journal = type.NumberedAt == DocumentNumbering.OnRegistration && main.AwaitsRegistration
            ? await FindJournalAsync(type, main, cancellationToken)
            : null;
        if (journal is null && type.NumberedAt == DocumentNumbering.OnRegistration)
        {
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var facts = journal is null ? new RegistrationFacts() : await DescribeAsync(main, journal, cancellationToken);
        var began = false;
        try
        {
            _ = await ModelRules.InTransactionAsync(
                db,
                async ct =>
                {
                    if (began)
                    {
                        // The connection failed and the strategy runs the body again: the tracked change belongs to the time
                        // before, so the caller begins anew.
                        throw new DbUpdateConcurrencyException("The save was interrupted; the document has to be read again.");
                    }

                    began = true;
                    try
                    {
                        if (journal is null)
                        {
                            await NumberAsync(package, type, ct);
                        }
                        else
                        {
                            _ = await registrar.RegisterAsync(package, journal, facts, registrarId: null, ct);
                        }
                    }
                    catch (DomainException exception)
                    {
                        LogUnnumbered(main.Id, exception.Message);
                    }

                    await db.SaveChangesAsync(ct);
                    return true;
                },
                cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, DocumentConfiguration.NumberIndex))
        {
            throw new DbUpdateConcurrencyException("Another document took the number meanwhile.", exception);
        }
    }

    /// <summary>
    /// The journal of a type, when it takes the document.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The journal, or <see langword="null"/> when a registrar has to choose one.</returns>
    private async Task<RegistrationJournal?> FindJournalAsync(DocumentType type, Document document, CancellationToken cancellationToken)
    {
        if (type.JournalId is not { } id)
        {
            return null;
        }

        var journal = await db.RegistrationJournals.AsNoTracking().Include(static j => j.Units).FirstOrDefaultAsync(j => j.Id == id, cancellationToken);
        return journal is { IsActive: true } && journal.Flow != DocumentFlow.Incoming && await registrar.AcceptsAsync(journal, document.OrganizationUnitId, cancellationToken)
            ? journal
            : null;
    }

    /// <summary>
    /// What is known of a document without a registrar: an outgoing one is addressed to the counterparties it names.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="journal">The journal.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts.</returns>
    private async Task<RegistrationFacts> DescribeAsync(Document document, RegistrationJournal journal, CancellationToken cancellationToken)
    {
        if (journal.Flow != DocumentFlow.Outgoing)
        {
            return new RegistrationFacts();
        }

        var addressees = await db.DocumentCounterparties.AsNoTracking()
            .Where(c => c.DocumentId == document.Id)
            .OrderBy(static c => c.Counterparty!.Name)
            .Select(static c => new { c.CounterpartyId, c.Counterparty!.Name })
            .ToListAsync(cancellationToken);
        if (addressees.Count == 0)
        {
            return new RegistrationFacts();
        }

        var names = string.Join("; ", addressees.Select(static a => a.Name));
        return new RegistrationFacts(
            CorrespondentId: addressees.Count == 1 ? addressees[0].CounterpartyId : null,
            CorrespondentName: names.Length <= DocumentRegistration.CorrespondentNameMaxLength ? names : $"{names[..(DocumentRegistration.CorrespondentNameMaxLength - 1)]}…");
    }

    /// <summary>
    /// Gives a document the next number of its type, which gives them at once (the document had another type before).
    /// </summary>
    /// <param name="package">The document with its annexes.</param>
    /// <param name="type">The type.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task NumberAsync(DocumentPackage package, DocumentType type, CancellationToken cancellationToken)
    {
        var unitId = package.Main.OrganizationUnitId;
        var unitCode = await db.OrganizationUnits.Where(u => u.Id == unitId).Select(static u => u.Code).FirstAsync(cancellationToken);
        package.Main.TakeNumber(await numbers.GetNextAsync(type, unitCode, cancellationToken));
        package.NumberAnnexes(former: null);
    }

    /// <summary>
    /// Logs a document that could not get its number by itself.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="reason">Why.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Document {DocumentId} was saved without a number and waits for a registrar: {Reason}")]
    private partial void LogUnnumbered(Guid documentId, string reason);
}
