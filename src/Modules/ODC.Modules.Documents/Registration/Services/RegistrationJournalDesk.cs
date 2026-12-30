using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Services;

/// <summary>
/// What the slices of the journals share: the rules a journal has among the others, its save, and who reads its book.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (which units are organizations).</param>
/// <param name="accessScope">Where the user's permissions count.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class RegistrationJournalDesk(OrganizationDbContext db, Catalog catalog, IAccessScope accessScope, IAuditLogger audit)
{
    /// <summary>
    /// The error code of a code or a name another journal has.
    /// </summary>
    public const string TakenErrorCode = "registration_journal_taken";

    /// <summary>
    /// The error code of a template that would give the indexes of another journal or the numbers of a type.
    /// </summary>
    public const string TemplateTakenErrorCode = "registration_journal_template_taken";

    /// <summary>
    /// The error code of a deletion of a journal that holds documents, or that a type names.
    /// </summary>
    public const string InUseErrorCode = "registration_journal_in_use";

    /// <summary>
    /// The error of a journal that does not exist in this organization's database, or that the user does not read.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Журнал реєстрації не знайдено."));

    /// <summary>
    /// The error of a deletion of a journal that is used.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error InUse() => Error.Conflict(Texts.T("У журналі вже є документи або його обрано у виді документа, тому його не можна видалити. Зробіть його неактивним."), InUseErrorCode);

    /// <summary>
    /// Checks what a journal needs of the others: room for one more, a free code and name, indexes of its own that fit, and
    /// units of the organization.
    /// </summary>
    /// <param name="journal">The journal as it is going to be saved.</param>
    /// <param name="isNew">Whether it is a new one: then the caller's transaction, which saves it, holds the limit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckAsync(RegistrationJournal journal, bool isNew, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(journal);
        if (isNew)
        {
            await CountLimits.LockAsync(db, "registration-journals", null, cancellationToken);
        }

        // The journals of the appeals are on no list: a journal of documents may have the code or the name of one, but not
        // its indexes.
        var others = await db.RegistrationJournals.IgnoreQueryFilters().AsNoTracking()
            .Where(j => j.Id != journal.Id)
            .Select(static j => new { j.Code, j.Name, j.IndexTemplate, j.IsForAppeals })
            .ToListAsync(cancellationToken);
        if (isNew && others.Count(static j => !j.IsForAppeals) >= RegistrationJournal.MaxJournals)
        {
            return Error.Validation(Texts.T("В організації вже {0} журналів реєстрації. Видаліть непотрібні, щоб додати новий.", RegistrationJournal.MaxJournals), "registration_journal_limit");
        }

        var ofDocuments = others.FindAll(static j => !j.IsForAppeals);
        if (ofDocuments.Exists(j => string.Equals(j.Code, journal.Code, StringComparison.OrdinalIgnoreCase) || string.Equals(j.Name, journal.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Taken();
        }

        var template = NumberTemplates.OfJournal(journal.IndexTemplate, journal.Code);
        var types = await db.DocumentTypes.AsNoTracking().Select(static t => new { t.Code, t.NumberTemplate }).ToListAsync(cancellationToken);
        if (others.Exists(j => string.Equals(NumberTemplates.OfJournal(j.IndexTemplate, j.Code), template, StringComparison.OrdinalIgnoreCase))
            || types.Exists(t => NumberTemplates.Resolve(template, t.Code) == NumberTemplates.Resolve(t.NumberTemplate, t.Code)))
        {
            return Error.Conflict(Texts.T("Інший журнал або вид документа вже має такий шаблон, тому номери збігалися б. Додайте до шаблону позначку {0} або власний префікс.", "{j}"), TemplateTakenErrorCode);
        }

        var longestUnit = await db.OrganizationUnits.AsNoTracking()
            .OrderByDescending(static u => u.Code.Length)
            .Select(static u => u.Code)
            .FirstOrDefaultAsync(cancellationToken);
        var longestType = types.MaxBy(static t => t.Code.Length)?.Code;
        if (!NumberTemplates.FitsWithAnnexes(template, longestType ?? string.Empty, longestUnit ?? string.Empty))
        {
            return Error.Validation(Texts.T("Індекс за цим шаблоном буде задовгим. Скоротіть шаблон."));
        }

        var units = journal.Units.Select(static u => u.UnitId).ToList();
        return units.Count > 0 && await db.OrganizationUnits.CountAsync(u => units.Contains(u.Id), cancellationToken) != units.Count
            ? Error.Validation(Texts.T("Оберіть підрозділи зі списку."))
            : null;
    }

    /// <summary>
    /// Saves the change with its audit entry; a code or a name another request took meanwhile is refused like one taken
    /// before.
    /// </summary>
    /// <param name="journal">The journal.</param>
    /// <param name="auditAction">The audit action code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> SaveAsync(RegistrationJournal journal, string auditAction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(journal);
        Revisions.CountParts<RegistrationJournal, RegistrationJournalUnit>(db, journal, static j => j.Name);
        audit.Add(auditAction, nameof(RegistrationJournal), journal.Id.ToString(), $"«{journal.Name}» ({journal.Code})");
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, RegistrationConfiguration.CodeIndex)
            || DatabaseErrors.IsUniqueViolation(exception, RegistrationConfiguration.NameIndex))
        {
            return Taken();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsForeignKeyViolation(exception) && db.Entry(journal).State == EntityState.Deleted)
        {
            // A document was registered between the check and the deletion.
            return InUse();
        }
    }

    /// <summary>
    /// The journals whose books the user reads: whoever registers or manages the documents of an organization reads those
    /// that take documents of its units.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The journals with their units, in their order.</returns>
    public async Task<List<RegistrationJournal>> GetReadableAsync(CancellationToken cancellationToken)
    {
        var registers = await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Register, cancellationToken);
        var manages = await accessScope.GetAdministrationScopeAsync(Permissions.Documents.Manage, cancellationToken);
        if (registers.Units is { Count: 0 } && manages.Units is { Count: 0 })
        {
            return [];
        }

        var journals = await db.RegistrationJournals.AsNoTracking()
            .Include(static j => j.Units)
            .OrderBy(static j => j.SortOrder)
            .ThenBy(static j => j.Name)
            .ToListAsync(cancellationToken);
        if (registers.IsCabinetWide || manages.IsCabinetWide || journals.TrueForAll(static j => j.Units.Count == 0))
        {
            return journals;
        }

        var hierarchy = await UnitHierarchy.LoadAsync(db, catalog, cancellationToken);
        return journals.FindAll(j => j.Units.Count == 0
            || hierarchy.WithDescendants(j.Units.Select(static u => u.UnitId)).Any(u => registers.Contains(u) || manages.Contains(u)));
    }

    /// <summary>
    /// The error of a code or a name another journal has.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Taken() => Error.Conflict(Texts.T("Журнал з таким кодом або назвою вже є. Вкажіть інші."), TakenErrorCode);
}
