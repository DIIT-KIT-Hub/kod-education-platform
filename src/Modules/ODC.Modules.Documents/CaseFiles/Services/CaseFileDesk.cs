using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The shared rules of the cases (scoped). A case is seen by whoever may view documents in the organization of its unit, kept
/// by whoever holds <c>documents.casefiles</c> there, and its destruction is decided by <c>documents.destroy</c> there. A guest
/// of the organization sees no case at all.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="access">Where a permission of the user applies.</param>
/// <param name="visibility">Whether the user is a guest.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="time">The clock.</param>
internal sealed class CaseFileDesk(OrganizationDbContext db, IAccessScope access, DocumentVisibility visibility, IAuditLogger audit, TimeProvider time)
{
    /// <summary>
    /// The error code of an index another case of the year has.
    /// </summary>
    public const string IndexTakenCode = "casefile_index_taken";

    /// <summary>
    /// The error code of a case with a document whose work is not over.
    /// </summary>
    public const string UnfinishedCode = "casefile_unfinished";

    /// <summary>
    /// Gets the Kyiv day.
    /// </summary>
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), KyivTime.Zone).DateTime);

    /// <summary>
    /// The error of a case that does not exist or is not the user's to see.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Справу не знайдено."));

    /// <summary>
    /// The refusal of a case with a document whose work is not over.
    /// </summary>
    /// <param name="number">The registration number of the document, or its title while it has none.</param>
    /// <returns>The error.</returns>
    public static Error Unfinished(string number)
        => Error.Conflict(Texts.T("Роботу з документом {0} ще не завершено. Спершу завершіть її.", number), UnfinishedCode);

    /// <summary>
    /// Restricts cases to those of a scope.
    /// </summary>
    /// <param name="cases">The cases.</param>
    /// <param name="scope">The scope.</param>
    /// <returns>The restricted query.</returns>
    public static IQueryable<CaseFile> Within(IQueryable<CaseFile> cases, AdministrationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (scope.Units is null)
        {
            return cases;
        }

        var units = scope.Units.ToList();
        return cases.Where(c => units.Contains(c.OrganizationUnitId));
    }

    /// <summary>
    /// Where the user sees the cases.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope.</returns>
    public Task<AdministrationScope> GetViewScopeAsync(CancellationToken cancellationToken) => ScopeAsync(Permissions.Documents.View, cancellationToken);

    /// <summary>
    /// Where the user keeps the cases.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope.</returns>
    public Task<AdministrationScope> GetKeepScopeAsync(CancellationToken cancellationToken) => ScopeAsync(Permissions.Documents.KeepCaseFiles, cancellationToken);

    /// <summary>
    /// Where the user decides on the destruction of documents.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope.</returns>
    public Task<AdministrationScope> GetDestroyScopeAsync(CancellationToken cancellationToken) => ScopeAsync(Permissions.Documents.Destroy, cancellationToken);

    /// <summary>
    /// Finds a case the user keeps.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The case (tracked), or the refusal: 404 for one the user does not see, 403 for one they only see.</returns>
    public async Task<Result<CaseFile>> FindKeptAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await db.CaseFiles.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (found is null || !(await GetViewScopeAsync(cancellationToken)).Contains(found.OrganizationUnitId))
        {
            return NotFound();
        }

        return (await GetKeepScopeAsync(cancellationToken)).Contains(found.OrganizationUnitId) ? found : Error.Forbidden();
    }

    /// <summary>
    /// Checks the unit a case is given to: an active one the user keeps the cases of.
    /// </summary>
    /// <param name="unitId">The unit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckUnitAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var scope = await GetKeepScopeAsync(cancellationToken);
        return scope.Contains(unitId) && await db.OrganizationUnits.AnyAsync(u => u.Id == unitId && u.IsActive, cancellationToken)
            ? null
            : Error.Validation(Texts.T("Оберіть підрозділ своєї організації."));
    }

    /// <summary>
    /// Finds a document of the cases whose work is not over (the rule of <see cref="Document.CanBeFiled"/>), or whose parties
    /// are deciding on its annulment.
    /// </summary>
    /// <param name="caseIds">The cases.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its registration number, or <see langword="null"/>.</returns>
    public Task<string?> FindUnfinishedAsync(IReadOnlyCollection<Guid> caseIds, CancellationToken cancellationToken)
    {
        var rounds = db.AcquaintanceRounds;
        var resolutions = db.Resolutions;
        return db.Documents.AsNoTracking()
            .Where(d => d.CaseFileId != null && caseIds.Contains(d.CaseFileId.Value))
            .Where(d => (d.AnnulmentActId != null && d.AnnulledAt == null)
                || (d.Status != DocumentStatus.Signed
                    && d.Status != DocumentStatus.Approved
                    && d.Status != DocumentStatus.Annulled
                    && !(d.Status == DocumentStatus.Archived
                        && (d.ArchivedFrom == DocumentStatus.Signed || d.ArchivedFrom == DocumentStatus.Approved || d.ArchivedFrom == DocumentStatus.Annulled)))
                || rounds.Any(r => r.DocumentId == d.Id && r.State == AcquaintanceRoundState.Open)
                || resolutions.Any(r => r.DocumentId == d.Id && (r.State == ResolutionState.Active || r.State == ResolutionState.Draft)))
            .Select(static d => d.RegistrationNumber ?? d.Title)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Takes the lock of the limit of the cases of a year (<see cref="CaseFile.MaxPerYear"/>) before they are counted, until the
    /// caller's transaction ends.
    /// </summary>
    /// <param name="year">The year.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task LockYearAsync(int year, CancellationToken cancellationToken)
        => CountLimits.LockAsync(db, string.Create(CultureInfo.InvariantCulture, $"case-files:{year}"), null, cancellationToken);

    /// <summary>
    /// Records an action on a case.
    /// </summary>
    /// <param name="action">The audit action code.</param>
    /// <param name="caseFile">The case.</param>
    /// <param name="details">What follows its name in the details.</param>
    public void Record(string action, CaseFile caseFile, string? details = null)
    {
        ArgumentNullException.ThrowIfNull(caseFile);
        audit.Add(action, nameof(CaseFile), caseFile.Id.ToString(), details is null ? $"{caseFile.Name} «{caseFile.Title}»" : $"{caseFile.Name}: {details}");
    }

    /// <summary>
    /// Saves a change of the nomenclature.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or 409 when the index is taken.</returns>
    public async Task<Result> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, CaseFileConfiguration.IndexIndex))
        {
            return Error.Conflict(Texts.T("Справа з таким індексом у цьому році вже є. Вкажіть інший індекс."), IndexTakenCode);
        }
    }

    /// <summary>
    /// Where a permission of the user reaches the cases: nowhere for a guest.
    /// </summary>
    /// <param name="permission">The permission.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope.</returns>
    private async Task<AdministrationScope> ScopeAsync(string permission, CancellationToken cancellationToken)
        => visibility.IsGuest ? AdministrationScope.None : await access.GetAdministrationScopeAsync(permission, cancellationToken);
}
