using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Substitution.Domain;
using ODC.Modules.Documents.Substitution.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Substitution.Services;

/// <summary>
/// The rules of the absences (scoped): whose absences a person may see and record, who may be a substitute, and which
/// absences cannot stand beside each other. Guests have no part in them.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (who holds a permission).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="accessScope">Where the user manages people.</param>
/// <param name="powers">Compares what people hold with what the user holds.</param>
/// <param name="organization">Why the user acts in the organization.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AbsenceDesk(
    OrganizationDbContext db,
    Catalog catalog,
    ICurrentUser currentUser,
    IAccessScope accessScope,
    AccountPowers powers,
    OrganizationContext organization,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The error code of days that meet another absence of the person.
    /// </summary>
    public const string OverlapCode = "absence_overlap";

    /// <summary>
    /// The error code of a substitute who is away in these days themselves.
    /// </summary>
    public const string SubstituteAbsentCode = "substitute_absent";

    /// <summary>
    /// The error code of an absence of a person who stands in for somebody in these days.
    /// </summary>
    public const string SubstituteOfOthersCode = "absence_of_substitute";

    /// <summary>
    /// Gets today in Kyiv time.
    /// </summary>
    public DateOnly Today => DeadlineRules.DayOf(timeProvider.GetUtcNow());

    /// <summary>
    /// The error of a person whose absences the user has nothing to do with.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Користувача не знайдено."));

    /// <summary>
    /// Whether the current user may see and record the absences of a person: their own, or those of somebody who works in an
    /// organization where a position of theirs grants <c>users.manage</c>.
    /// </summary>
    /// <param name="memberId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may; never for a person who does not work here.</returns>
    public async Task<bool> MayManageAsync(Guid memberId, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me || organization.Access == OrganizationAccess.Guest)
        {
            return false;
        }

        var units = await FindUnitsAsync(memberId, cancellationToken);
        if (units.Count == 0)
        {
            return false;
        }

        return memberId == me || (await accessScope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken)).Overlaps(units);
    }

    /// <summary>
    /// Refuses to name or to take away a substitute of a person the current user may manage: for themselves never, for somebody
    /// else unless every position of that person is theirs to manage and the person holds nothing more than they do. A substitute
    /// sees and decides everything that waits for the absent person, in every organization of this database, so an administrator
    /// of accounts would else open the head's documents, or those of the upper organization, to an accomplice (reviews R2-E02,
    /// R1-F01).
    /// </summary>
    /// <param name="memberId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/> when they may.</returns>
    public async Task<Error?> CheckRecordingAsync(Guid memberId, CancellationToken cancellationToken)
    {
        if (memberId == currentUser.Id)
        {
            return null;
        }

        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
        if (!scope.Covers(await FindUnitsAsync(memberId, cancellationToken)))
        {
            return Error.Forbidden(Texts.T("Ця людина працює і там, де Ви не керуєте користувачами. Відсутність і заступника записує вона сама у своєму профілі або адміністратор, який керує всіма її підрозділами."));
        }

        return (await powers.FindHoldingMoreAsync([memberId], scope, cancellationToken)).Count > 0
            ? Error.Forbidden(Texts.T("Ця людина має більше прав, ніж Ви. Відсутність і заступника записує вона сама у своєму профілі або адміністратор із такими самими правами."))
            : null;
    }

    /// <summary>
    /// Who may stand in for a person: whoever works here and may do on a route everything the person may be asked to.
    /// </summary>
    /// <param name="memberId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people.</returns>
    public async Task<IQueryable<Member>> GetPossibleSubstitutesAsync(Guid memberId, CancellationToken cancellationToken)
    {
        var signers = await db.GetMembersWithAsync(catalog, Permissions.Documents.Sign, cancellationToken);
        var readers = await db.GetMembersWithAsync(catalog, Permissions.Documents.View, cancellationToken);
        var people = readers.Where(m => m.Id != memberId && m.Positions.Any());
        if (!await signers.AnyAsync(m => m.Id == memberId, cancellationToken))
        {
            return people;
        }

        var signing = signers.Select(static m => m.Id);
        return people.Where(m => signing.Contains(m.Id));
    }

    /// <summary>
    /// Locks the people of an absence, so that two absences recorded at once see each other.
    /// </summary>
    /// <param name="people">The person and the substitute.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task LockAsync(Guid[] people, CancellationToken cancellationToken)
        => _ = await db.Database
            .SqlQuery<Guid>($"""SELECT id AS "Value" FROM members WHERE id = ANY({people}) ORDER BY id FOR NO KEY UPDATE""")
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Checks a new absence against the others, under the lock of its people.
    /// </summary>
    /// <param name="absence">The absence.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckAsync(MemberAbsence absence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(absence);
        var member = absence.MemberId;
        var substitute = absence.SubstituteId;
        var today = Today;
        var standing = db.MemberAbsences.AsNoTracking().Where(static a => a.EndedAt == null);
        if (await standing.CountAsync(a => a.MemberId == member && a.EndsOn >= today, cancellationToken) >= MemberAbsence.MaxPlanned)
        {
            return Error.Validation(Texts.T("Можна запланувати щонайбільше {0} відсутностей.", MemberAbsence.MaxPlanned));
        }

        var (from, to) = (absence.StartsOn, absence.EndsOn);
        var met = await standing
            .Where(a => a.StartsOn <= to && a.EndsOn >= from && (a.MemberId == member || a.MemberId == substitute || a.SubstituteId == member))
            .Select(static a => a.MemberId)
            .ToListAsync(cancellationToken);
        if (met.Contains(member))
        {
            return Error.Conflict(Texts.T("У ці дні вже записано іншу відсутність. Змініть дати або скасуйте її."), OverlapCode);
        }

        if (met.Contains(substitute))
        {
            return Error.Conflict(Texts.T("Обраний заступник сам відсутній у ці дні. Оберіть іншу людину або інші дати."), SubstituteAbsentCode);
        }

        return met.Count > 0
            ? Error.Conflict(Texts.T("У ці дні людина сама заступає іншу. Спершу змініть те заміщення."), SubstituteOfOthersCode)
            : null;
    }

    /// <summary>
    /// The units of a person's positions.
    /// </summary>
    /// <param name="memberId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units; none for a blocked person.</returns>
    private Task<List<Guid>> FindUnitsAsync(Guid memberId, CancellationToken cancellationToken)
        => db.Members.AsNoTracking()
            .Where(m => m.Id == memberId && m.IsActive)
            .SelectMany(static m => m.Positions)
            .Select(static p => p.OrganizationUnitId)
            .ToListAsync(cancellationToken);
}
