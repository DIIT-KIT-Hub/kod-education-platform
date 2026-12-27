using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// The shared rules of the citizens' appeals (scoped): who reads and manages which of them, whom one may be given to, and
/// how a change is made. A guest has nothing to do with them.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="visibility">Whether the user is a guest.</param>
/// <param name="accessScope">Where the user's positions grant a permission.</param>
/// <param name="catalog">The shared catalogs (whose roles open documents).</param>
/// <param name="audit">The audit logger.</param>
/// <param name="calendars">Reads the working days.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealDesk(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentVisibility visibility,
    IAccessScope accessScope,
    Catalog catalog,
    IAuditLogger audit,
    WorkCalendars calendars,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The error code of a person an appeal cannot be given to.
    /// </summary>
    public const string ExecutorErrorCode = "appeal_executor";

    /// <summary>
    /// The user's reading once it is worked out.
    /// </summary>
    private AppealReader? _reader;

    /// <summary>
    /// The error of an appeal the user does not see.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Звернення громадянина не знайдено."));

    /// <summary>
    /// The error of a unit whose appeals the user does not manage.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error WrongUnit() => Error.Validation(Texts.T("Оберіть підрозділ зі списку."));

    /// <summary>
    /// What the current user reads.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their reading, or <see langword="null"/> for a guest, who reads nothing.</returns>
    public async Task<AppealReader?> GetReaderAsync(CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me || visibility.IsGuest)
        {
            return null;
        }

        if (_reader is not null)
        {
            return _reader;
        }

        var absent = await ActiveAbsences.On(db, DeadlineRules.DayOf(timeProvider.GetUtcNow()))
            .Where(a => a.SubstituteId == me)
            .Select(static a => a.MemberId)
            .ToListAsync(cancellationToken);

        // Whoever administers every organization holds no position in this one.
        var isWhole = currentUser.Has(Permissions.Administration.AllOrganizations);
        _reader = new AppealReader(
            me,
            isWhole ? null : await accessScope.GetUnitScopeAsync(Permissions.Appeals.Manage, cancellationToken),
            isWhole ? null : await accessScope.GetUnitScopeAsync(Permissions.Appeals.View, cancellationToken),
            absent.ToHashSet());
        return _reader;
    }

    /// <summary>
    /// Finds an appeal the user reads, with its timeline and received documents.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The appeal with the user's reading, or <see langword="null"/>.</returns>
    public async Task<(AppealReader Reader, Appeal Appeal)?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await GetReaderAsync(cancellationToken) is not { } reader)
        {
            return null;
        }

        var appeal = await db.FirstOrDefaultSplitAsync(db.Appeals.Include(static a => a.Actions).Include(static a => a.Files), a => a.Id == id, cancellationToken);
        return appeal is not null && reader.Sees(appeal) ? (reader, appeal) : null;
    }

    /// <summary>
    /// Changes an appeal the user manages as they were shown it. One that moved on meanwhile answers 409: they decided about
    /// another state.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="revision">The revision they were shown.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="change">The change: its refusal, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public Task<Result> ManageAsync(Guid id, int revision, string action, Func<AppealChange, Task<Error?>> change, CancellationToken cancellationToken)
        => ChangeAsync(id, revision, action, static (reader, appeal) => reader.Manages(appeal), change, cancellationToken);

    /// <summary>
    /// Changes an appeal as its executor or its manager.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="revision">The revision they were shown.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="change">The change: its refusal, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public Task<Result> CarryOutAsync(Guid id, int revision, string action, Func<AppealChange, Task<Error?>> change, CancellationToken cancellationToken)
        => ChangeAsync(id, revision, action, static (reader, appeal) => reader.Manages(appeal) || reader.CarriesOut(appeal), change, cancellationToken);

    /// <summary>
    /// The working days of the organization.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The calendar.</returns>
    public Task<WorkCalendar> GetCalendarAsync(CancellationToken cancellationToken) => calendars.GetAsync(cancellationToken);

    /// <summary>
    /// The people an appeal may be given to: those who work here and open documents.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    public async Task<IQueryable<Member>> GetPossiblePeopleAsync(CancellationToken cancellationToken)
        => (await db.GetMembersWithAsync(catalog, Permissions.Documents.View, cancellationToken)).Where(static m => m.IsActive && m.Positions.Any());

    /// <summary>
    /// Refuses a unit or a person an appeal cannot be given to: the unit is an active one of the organizations where the user
    /// manages appeals.
    /// </summary>
    /// <param name="unitId">The unit.</param>
    /// <param name="executorId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckAssignmentAsync(Guid unitId, Guid? executorId, CancellationToken cancellationToken)
    {
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Appeals.Manage, cancellationToken);
        if (!scope.Contains(unitId) || !await IsActiveUnitAsync(unitId, cancellationToken))
        {
            return WrongUnit();
        }

        if (executorId is not { } person || await (await GetPossiblePeopleAsync(cancellationToken)).AnyAsync(m => m.Id == person, cancellationToken))
        {
            return null;
        }

        return Error.Validation(Texts.T("Виконавцем може бути лише працівник організації, який має доступ до документів."), ExecutorErrorCode);
    }

    /// <summary>
    /// Refuses an earlier appeal the user does not read, and for an appeal set aside as a repeated one also one that was not
    /// answered or came later.
    /// </summary>
    /// <param name="previousId">The earlier appeal.</param>
    /// <param name="repeated">The appeal that repeats it, or <see langword="null"/> for one being registered.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckPreviousAsync(Guid previousId, Appeal? repeated, CancellationToken cancellationToken)
    {
        if (await GetReaderAsync(cancellationToken) is not { } reader)
        {
            return NotFound();
        }

        var previous = await reader.Visible(db.Appeals.AsNoTracking())
            .Where(a => a.Id == previousId)
            .Select(static a => new { a.State, a.RegisteredAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (previous is null || repeated?.Id == previousId || repeated?.RegisteredAt < previous.RegisteredAt)
        {
            return Error.Validation(Texts.T("Попереднє звернення не знайдено. Оберіть інше, зареєстроване раніше."));
        }

        return repeated is null || previous.State == AppealState.Closed
            ? null
            : Error.Validation(Texts.T("Попереднє звернення ще не закрито з відповіддю, тому повторне треба розглянути."));
    }

    /// <summary>
    /// Whether a unit exists and is active.
    /// </summary>
    /// <param name="unitId">The unit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it is.</returns>
    public Task<bool> IsActiveUnitAsync(Guid unitId, CancellationToken cancellationToken)
        => db.OrganizationUnits.AnyAsync(u => u.Id == unitId && u.IsActive, cancellationToken);

    /// <summary>
    /// Audits a change by the index of the appeal alone: the applicant is never named.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="appeal">The appeal.</param>
    public void Record(string action, Appeal appeal)
    {
        ArgumentNullException.ThrowIfNull(appeal);
        audit.Add(action, nameof(Appeal), appeal.Id.ToString(), appeal.Index);
    }

    /// <summary>
    /// Changes an appeal and saves it with its audit entry.
    /// </summary>
    /// <param name="id">The appeal.</param>
    /// <param name="revision">The revision the user was shown.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="mayChange">Whether the change is theirs to make.</param>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    private async Task<Result> ChangeAsync(
        Guid id,
        int revision,
        string action,
        Func<AppealReader, Appeal, bool> mayChange,
        Func<AppealChange, Task<Error?>> change,
        CancellationToken cancellationToken)
    {
        if (await FindAsync(id, cancellationToken) is not (var reader, var appeal))
        {
            return NotFound();
        }

        if (!mayChange(reader, appeal))
        {
            return Error.Forbidden();
        }

        if (appeal.Revision != revision)
        {
            return Error.Concurrency();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            if (await change(new AppealChange(appeal, reader.UserId, timeProvider.GetUtcNow())) is { } refusal)
            {
                return refusal;
            }

            if (appeal.Revision == revision)
            {
                return Result.Success();
            }

            Record(action, appeal);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
