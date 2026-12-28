using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Letterheads.Persistence;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Persistence;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Modules.Documents.SavedRoutes.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.DocumentTypes.Services;

/// <summary>
/// What the slices of the document types share: the rules a type has among the others, its save, and the type a document
/// may take.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class DocumentTypeService(OrganizationDbContext db, IAuditLogger audit)
{
    /// <summary>
    /// The error code of a code or a name another type has.
    /// </summary>
    public const string TakenErrorCode = "document_type_taken";

    /// <summary>
    /// The error code of a numbering that would give the numbers of another type.
    /// </summary>
    public const string TemplateTakenErrorCode = "document_type_template_taken";

    /// <summary>
    /// The error code of a deletion of a type documents have.
    /// </summary>
    public const string InUseErrorCode = "document_type_in_use";

    /// <summary>
    /// The error code of a deletion of a type a base route of the organization names.
    /// </summary>
    public const string InRouteErrorCode = "document_type_in_route";

    /// <summary>
    /// The lock of the limit of the types (<see cref="CountLimits"/>), for everything that adds one.
    /// </summary>
    public const string LimitLock = "document-types";

    /// <summary>
    /// The error of a type that does not exist in this organization's database.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Вид документа не знайдено."));

    /// <summary>
    /// The error of a deletion of a type documents have.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error InUse() => Error.Conflict(Texts.T("Цей вид мають документи організації, тому його не можна видалити. Зробіть його неактивним, щоб автори його не обирали."), InUseErrorCode);

    /// <summary>
    /// The error of a deletion of a type base routes of the organization name.
    /// </summary>
    /// <param name="routes">How many.</param>
    /// <returns>The error.</returns>
    public static Error InRoute(int routes)
        => Error.Conflict(Texts.T("Цей вид зазначено в базових маршрутах організації (кількість: {0}), тому його не можна видалити. Змініть ці маршрути або зробіть вид неактивним.", routes), InRouteErrorCode);

    /// <summary>
    /// Counts the base routes that name a type: those written for its documents, and those with a condition that asks for it. A
    /// personal route names none (<see cref="SavedRoute.WriteFor"/>), so the count tells nothing of anybody's own routes.
    /// </summary>
    /// <param name="id">The type.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many.</returns>
    public async Task<int> CountRoutesNamingAsync(Guid id, CancellationToken cancellationToken)
    {
        // The conditions are kept as JSON, and there are at most SavedRoute.MaxShared base routes.
        var routes = await db.SavedRoutes.AsNoTracking()
            .Where(static r => r.IsShared)
            .Select(static r => new { r.ForTypeId, r.ConditionalStages })
            .ToListAsync(cancellationToken);
        return routes.Count(r => r.ForTypeId == id || r.ConditionalStages.SelectMany(static s => s.Conditions).SelectMany(StageConditions.TypesOf).Contains(id));
    }

    /// <summary>
    /// Finds the type an author chose for a document: an active one, or the one the document has already.
    /// </summary>
    /// <param name="id">The type.</param>
    /// <param name="current">The type of the document, for one that exists.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The type, or the refusal.</returns>
    public async Task<Result<DocumentType>> FindForDocumentAsync(Guid id, Guid? current, CancellationToken cancellationToken)
    {
        var type = await db.DocumentTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        return type is not null && (type.IsActive || type.Id == current)
            ? type
            : Error.Validation(Texts.T("Оберіть вид документа зі списку."));
    }

    /// <summary>
    /// The flow of the documents of a type: that of the journal they are registered in.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The flow (internal without a journal).</returns>
    public async Task<DocumentFlow> GetFlowAsync(DocumentType type, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.JournalId is { } journal
            ? await db.RegistrationJournals.Where(j => j.Id == journal).Select(static j => j.Flow).FirstOrDefaultAsync(cancellationToken)
            : DocumentFlow.Internal;
    }

    /// <summary>
    /// Checks what a type needs of the others: room for one more, a free code and name, numbers of its own and a base route
    /// of the organization.
    /// </summary>
    /// <param name="type">The type as it is going to be saved.</param>
    /// <param name="isNew">Whether it is a new one: then the caller's transaction, which saves it, holds the limit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckAsync(DocumentType type, bool isNew, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (isNew)
        {
            await CountLimits.LockAsync(db, LimitLock, null, cancellationToken);
        }

        var others = await db.DocumentTypes.AsNoTracking()
            .Where(t => t.Id != type.Id)
            .Select(static t => new { t.Code, t.Name, t.NumberTemplate, t.HasOwnNumbers })
            .ToListAsync(cancellationToken);
        if (isNew && others.Count >= DocumentType.MaxTypes)
        {
            return Error.Validation(Texts.T("В організації вже {0} видів документів. Видаліть непотрібні, щоб додати новий.", DocumentType.MaxTypes), "document_type_limit");
        }

        if (others.Exists(t => string.Equals(t.Code, type.Code, StringComparison.OrdinalIgnoreCase) || string.Equals(t.Name, type.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Taken();
        }

        var numbers = NumberTemplates.Resolve(type.NumberTemplate, type.Code);
        if (others.Exists(t => (t.HasOwnNumbers || type.HasOwnNumbers) && NumberTemplates.Resolve(t.NumberTemplate, t.Code) == numbers))
        {
            return Error.Conflict(Texts.T("Інший вид документа вже має такий шаблон номера, тому номери збігалися б. Додайте до шаблону позначку {0} або власний префікс.", "{code}"), TemplateTakenErrorCode);
        }

        // A journal gives the numbers of its documents to the same register, so the two never read the same.
        var journals = await db.RegistrationJournals.AsNoTracking().ToListAsync(cancellationToken);
        if (journals.Exists(j => NumberTemplates.Resolve(NumberTemplates.OfJournal(j.IndexTemplate, j.Code), type.Code) == numbers))
        {
            return Error.Conflict(Texts.T("Журнал реєстрації вже має такий шаблон номера, тому номери збігалися б. Додайте до шаблону власний префікс."), TemplateTakenErrorCode);
        }

        if (type.JournalId is { } journal && !journals.Exists(j => j.Id == journal && j.Flow != DocumentFlow.Incoming))
        {
            return Error.Validation(Texts.T("Оберіть журнал вихідних або внутрішніх документів зі списку."));
        }

        // An inactive letterhead stays with a type that has it already and is not chosen anew.
        if (type.LetterheadId is { } letterhead
            && !await db.Letterheads.AnyAsync(l => l.Id == letterhead && (l.IsActive || db.Set<DocumentType>().Any(t => t.Id == type.Id && t.LetterheadId == letterhead)), cancellationToken))
        {
            return Error.Validation(Texts.T("Оберіть бланк зі списку."));
        }

        var longest = await db.OrganizationUnits.AsNoTracking()
            .OrderByDescending(static u => u.Code.Length)
            .Select(static u => u.Code)
            .FirstOrDefaultAsync(cancellationToken);
        if (!NumberTemplates.Fits(type.NumberTemplate, type.Code, longest ?? string.Empty))
        {
            return Error.Validation(Texts.T("Номер за цим шаблоном буде довшим за {0} символів. Скоротіть шаблон.", Document.RegistrationNumberMaxLength));
        }

        return type.DefaultRouteId is { } route && !await db.SavedRoutes.AnyAsync(r => r.Id == route && r.IsShared, cancellationToken)
            ? Error.Validation(Texts.T("Оберіть базовий маршрут організації зі списку."))
            : null;
    }

    /// <summary>
    /// Saves the change with its audit entry; a code or a name another request took meanwhile is refused like one taken
    /// before.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="auditAction">The audit action code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> SaveAsync(DocumentType type, string auditAction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(type);
        audit.Add(auditAction, nameof(DocumentType), type.Id.ToString(), $"«{type.Name}» ({type.Code})");
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, DocumentTypeConfiguration.CodeIndex)
            || DatabaseErrors.IsUniqueViolation(exception, DocumentTypeConfiguration.NameIndex))
        {
            return Taken();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsForeignKeyViolation(exception) && db.Entry(type).State == EntityState.Deleted)
        {
            // A document took the type between the check and the deletion.
            return InUse();
        }
    }

    /// <summary>
    /// The error of a code or a name another type has.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Taken() => Error.Conflict(Texts.T("Вид документа з таким кодом або назвою вже є. Вкажіть інші."), TakenErrorCode);
}
