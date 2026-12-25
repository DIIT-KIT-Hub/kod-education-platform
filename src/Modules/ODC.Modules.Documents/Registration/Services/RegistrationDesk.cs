using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Services;

/// <summary>
/// What the slices that register documents share: whose documents a registrar registers, the journal they choose, the
/// correspondent, and the same document of a correspondent registered before.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (which units are organizations).</param>
/// <param name="accessScope">Where the user's permissions count.</param>
/// <param name="documents">Who sees a document.</param>
/// <param name="registrar">Which units a journal takes.</param>
internal sealed class RegistrationDesk(OrganizationDbContext db, Catalog catalog, IAccessScope accessScope, DocumentService documents, JournalRegistrar registrar)
{
    /// <summary>
    /// The error code of a document of a correspondent that is registered already.
    /// </summary>
    public const string DuplicateErrorCode = "registration_duplicate";

    /// <summary>
    /// The error of a document that is registered already.
    /// </summary>
    /// <param name="duplicate">The earlier registration.</param>
    /// <returns>The error.</returns>
    public static Error Duplicate(DuplicateRegistrationDto duplicate)
    {
        ArgumentNullException.ThrowIfNull(duplicate);
        return Error.Conflict(
            Texts.T("Цей документ кореспондента вже зареєстровано: № {0} від {1}.", duplicate.Index, duplicate.RegisteredOn.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)),
            DuplicateErrorCode);
    }

    /// <summary>
    /// Whether an exception says that a registration of the same document of a correspondent was a moment faster.
    /// </summary>
    /// <param name="exception">The exception of the save.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsDuplicate(DbUpdateException exception)
        => DatabaseErrors.IsUniqueViolation(exception, RegistrationConfiguration.DirectoryDuplicateIndex)
            || DatabaseErrors.IsUniqueViolation(exception, RegistrationConfiguration.NamedDuplicateIndex);

    /// <summary>
    /// The units whose documents the user registers: those of the organizations where a position grants it.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope.</returns>
    public Task<AdministrationScope> GetScopeAsync(CancellationToken cancellationToken)
        => accessScope.GetAdministrationScopeAsync(Permissions.Documents.Register, cancellationToken);

    /// <summary>
    /// The active units in the order of the tree, those a person may choose.
    /// </summary>
    /// <param name="offers">Whether a unit is offered.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units with their depth in the whole tree.</returns>
    public async Task<List<UnitOptionDto>> ListUnitsAsync(Func<Guid, bool> offers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(offers);
        var organizationTypes = await catalog.GetOrganizationTypeIdsAsync(cancellationToken);
        var units = await db.OrganizationUnits.AsNoTracking()
            .Where(static u => u.IsActive)
            .Select(u => new { u.Id, u.ParentId, u.Name, u.Code, IsOrganization = organizationTypes.Contains(u.TypeId), u.SortOrder })
            .ToListAsync(cancellationToken);
        var children = units.ToLookup(static u => u.ParentId);
        var offered = new List<UnitOptionDto>();
        void Walk(Guid? parentId, int depth)
        {
            foreach (var unit in children[parentId].OrderBy(static u => u.SortOrder).ThenBy(static u => u.Name, StringComparer.CurrentCulture))
            {
                if (offers(unit.Id))
                {
                    offered.Add(new UnitOptionDto(unit.Id, unit.Name, unit.Code, unit.IsOrganization, depth));
                }

                Walk(unit.Id, depth + 1);
            }
        }

        Walk(null, 0);
        return offered;
    }

    /// <summary>
    /// Finds the journal a registrar chose for a document of a unit.
    /// </summary>
    /// <param name="id">The journal.</param>
    /// <param name="unitId">The unit of the document.</param>
    /// <param name="isIncoming">Whether the document was received.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The journal, or the refusal.</returns>
    public async Task<Result<RegistrationJournal>> FindJournalAsync(Guid id, Guid unitId, bool isIncoming, CancellationToken cancellationToken)
    {
        var journal = await db.RegistrationJournals.AsNoTracking().Include(static j => j.Units).FirstOrDefaultAsync(j => j.Id == id, cancellationToken);
        return journal is { IsActive: true } && (journal.Flow == DocumentFlow.Incoming) == isIncoming && await registrar.AcceptsAsync(journal, unitId, cancellationToken)
            ? journal
            : Error.Validation(Texts.T("Оберіть журнал зі списку: він має бути активним і вести документи цього підрозділу."));
    }

    /// <summary>
    /// The active journals a document of a unit may be registered in.
    /// </summary>
    /// <param name="unitId">The unit of the document.</param>
    /// <param name="isIncoming">Whether the document was received.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The journals in their order.</returns>
    public async Task<IReadOnlyList<RegistrationJournalOptionDto>> ListJournalsAsync(Guid unitId, bool isIncoming, CancellationToken cancellationToken)
    {
        var journals = await db.RegistrationJournals.AsNoTracking()
            .Include(static j => j.Units)
            .Where(j => j.IsActive && (j.Flow == DocumentFlow.Incoming) == isIncoming)
            .OrderBy(static j => j.SortOrder)
            .ThenBy(static j => j.Name)
            .ToListAsync(cancellationToken);
        var options = new List<RegistrationJournalOptionDto>(journals.Count);
        foreach (var journal in journals)
        {
            if (await registrar.AcceptsAsync(journal, unitId, cancellationToken))
            {
                options.Add(new RegistrationJournalOptionDto(journal.Id, RegistrationJournalNames.Display(journal.Name, journal.IsBuiltIn), journal.Flow));
            }
        }

        return options;
    }

    /// <summary>
    /// Completes what the registrar wrote: a correspondent of the directory gives its name, which the journal keeps as it is
    /// now.
    /// </summary>
    /// <param name="facts">The facts.</param>
    /// <param name="current">The correspondent the journal names already: it may be inactive.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or the refusal.</returns>
    public async Task<Result<RegistrationFacts>> CompleteAsync(RegistrationFacts facts, Guid? current, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.CorrespondentId is not { } id)
        {
            return facts;
        }

        var name = await db.Counterparties.Where(c => c.Id == id && (c.IsActive || c.Id == current)).Select(static c => c.Name).FirstOrDefaultAsync(cancellationToken);
        return name is null
            ? Error.Validation(Texts.T("Оберіть кореспондента зі списку або вкажіть його назву."))
            : facts with { CorrespondentName = name };
    }

    /// <summary>
    /// Finds an earlier registration of the same incoming document: the same correspondent (in the directory, or by the same
    /// name), number and date. Without a number or a date nothing tells two documents of a correspondent apart.
    /// </summary>
    /// <param name="facts">The completed facts (<see cref="CompleteAsync"/>).</param>
    /// <param name="except">The document whose own registration does not count.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The registration, or <see langword="null"/>.</returns>
    public async Task<DuplicateRegistrationDto?> FindDuplicateAsync(RegistrationFacts facts, Guid? except, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var key = DocumentRegistration.KeyOf(facts.CorrespondentName);
        if (DocumentRegistration.NumberOf(facts.CorrespondentNumber) is not { } number || facts.CorrespondentDate is not { } date || (facts.CorrespondentId is null && key is null))
        {
            return null;
        }

        var id = facts.CorrespondentId;
        var found = await db.DocumentRegistrations.AsNoTracking()
            .Where(r => r.Flow == DocumentFlow.Incoming && r.CorrespondentNumber == number && r.CorrespondentDate == date && r.DocumentId != except)
            .Where(r => (id != null && r.CorrespondentId == id) || (key != null && r.CorrespondentKey == key))
            .OrderBy(static r => r.RegisteredAt)
            .Select(static r => new { r.DocumentId, r.Index, r.RegisteredOn })
            .FirstOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return null;
        }

        return new DuplicateRegistrationDto(found.Index, found.RegisteredOn, await documents.IsVisibleAsync(found.DocumentId, cancellationToken) ? found.DocumentId : null);
    }
}
