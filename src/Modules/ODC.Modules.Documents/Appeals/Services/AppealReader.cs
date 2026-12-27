using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// What the current user reads of the citizens' appeals. A manager reads and changes those their unit (or one under it)
/// registered or answers; a viewer reads them, the applicant only of those their unit answers; the executor, and whoever
/// stands in for an absent one, reads their own whole.
/// </summary>
/// <param name="UserId">The user.</param>
/// <param name="Managed">The units whose appeals they manage, or <see langword="null"/> for every one.</param>
/// <param name="Viewed">The units whose appeals they view, or <see langword="null"/> for every one.</param>
/// <param name="Absent">The people they stand in for today.</param>
internal sealed record AppealReader(Guid UserId, IReadOnlySet<Guid>? Managed, IReadOnlySet<Guid>? Viewed, IReadOnlySet<Guid> Absent)
{
    /// <summary>
    /// Gets a value indicating whether the user manages the appeals of any unit.
    /// </summary>
    public bool ManagesAny => Managed is null or { Count: > 0 };

    /// <summary>
    /// Gets a value indicating whether the user reads the appeals of any unit, not only their own.
    /// </summary>
    public bool ReadsUnits => ManagesAny || Viewed is null or { Count: > 0 };

    /// <summary>
    /// Whether the user manages the appeals of a unit.
    /// </summary>
    /// <param name="unitId">The unit.</param>
    /// <returns>Whether they do.</returns>
    public bool ManagesUnit(Guid unitId) => Managed is null || Managed.Contains(unitId);

    /// <summary>
    /// Whether the user manages an appeal.
    /// </summary>
    /// <param name="appeal">The appeal.</param>
    /// <returns>Whether they do.</returns>
    public bool Manages(Appeal appeal)
    {
        ArgumentNullException.ThrowIfNull(appeal);
        return ManagesUnit(appeal.RegistrationUnitId) || ManagesUnit(appeal.ResponsibleUnitId);
    }

    /// <summary>
    /// Whether the user carries an appeal out, themselves or for an absent colleague.
    /// </summary>
    /// <param name="appeal">The appeal.</param>
    /// <returns>Whether they do.</returns>
    public bool CarriesOut(Appeal appeal)
    {
        ArgumentNullException.ThrowIfNull(appeal);
        return appeal.ExecutorId is { } executor && (executor == UserId || (appeal.IsOpen && Absent.Contains(executor)));
    }

    /// <summary>
    /// Whether the user reads an appeal at all.
    /// </summary>
    /// <param name="appeal">The appeal.</param>
    /// <returns>Whether they do.</returns>
    public bool Sees(Appeal appeal)
        => Manages(appeal) || CarriesOut(appeal) || Viewed is null || Viewed.Contains(appeal.RegistrationUnitId) || Viewed.Contains(appeal.ResponsibleUnitId);

    /// <summary>
    /// Whether the user reads who turned and what was written about it.
    /// </summary>
    /// <param name="appeal">The appeal.</param>
    /// <returns>Whether they do.</returns>
    public bool SeesApplicant(Appeal appeal)
        => Manages(appeal) || CarriesOut(appeal) || Viewed is null || Viewed.Contains(appeal.ResponsibleUnitId);

    /// <summary>
    /// Narrows a query to the appeals the user reads (<see cref="Sees"/> in the database).
    /// </summary>
    /// <param name="appeals">The appeals.</param>
    /// <returns>The narrowed query.</returns>
    public IQueryable<Appeal> Visible(IQueryable<Appeal> appeals)
    {
        if (Managed is null || Viewed is null)
        {
            return appeals;
        }

        List<Guid> units = [.. Managed.Union(Viewed)];
        List<Guid> absent = [.. Absent];
        var me = UserId;
        return appeals.Where(a => units.Contains(a.RegistrationUnitId)
            || units.Contains(a.ResponsibleUnitId)
            || a.ExecutorId == me
            || (a.ClosedAt == null && a.State != AppealState.Answered && a.ExecutorId != null && absent.Contains(a.ExecutorId.Value)));
    }

    /// <summary>
    /// Sorts appeals by the applicant as the user is shown them (<see cref="SeesApplicant"/> in the database): an appeal whose
    /// applicant is hidden from them, erased or unknown comes last in either direction, so its place tells nothing of the name.
    /// </summary>
    /// <param name="appeals">The appeals.</param>
    /// <param name="descending">Whether the last name of the alphabet comes first.</param>
    /// <returns>The ordered query.</returns>
    public IQueryable<Appeal> ByApplicant(IQueryable<Appeal> appeals, bool descending)
    {
        var seesAll = Managed is null || Viewed is null;
        List<Guid> managed = [.. Managed ?? new HashSet<Guid>()];
        List<Guid> viewed = [.. Viewed ?? new HashSet<Guid>()];
        List<Guid> absent = [.. Absent];
        var me = UserId;
        var named = appeals.Select(a => new
        {
            Appeal = a,
            Name = seesAll
                || managed.Contains(a.RegistrationUnitId)
                || managed.Contains(a.ResponsibleUnitId)
                || viewed.Contains(a.ResponsibleUnitId)
                || a.ExecutorId == me
                || (a.ClosedAt == null && a.State != AppealState.Answered && a.ExecutorId != null && absent.Contains(a.ExecutorId.Value))
                    ? a.ApplicantName
                    : null,
        });
        var lastUnnamed = named.OrderBy(static r => r.Name == null);
        var sorted = descending ? lastUnnamed.ThenByDescending(static r => r.Name) : lastUnnamed.ThenBy(static r => r.Name);
        return sorted.ThenBy(static r => r.Appeal.Id).Select(static r => r.Appeal);
    }

    /// <summary>
    /// Narrows a query to the appeals the user carries out (<see cref="CarriesOut"/> in the database).
    /// </summary>
    /// <param name="appeals">The appeals.</param>
    /// <returns>The narrowed query.</returns>
    public IQueryable<Appeal> CarriedOut(IQueryable<Appeal> appeals)
    {
        List<Guid> absent = [.. Absent];
        var me = UserId;
        return appeals.Where(a => a.ExecutorId == me
            || (a.ClosedAt == null && a.State != AppealState.Answered && a.ExecutorId != null && absent.Contains(a.ExecutorId.Value)));
    }
}
