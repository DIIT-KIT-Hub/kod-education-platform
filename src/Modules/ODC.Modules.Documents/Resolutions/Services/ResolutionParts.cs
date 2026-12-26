using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// Which parts of resolutions are a person's: their own, those that wait now for somebody they stand in for today
/// (<see cref="ActiveAbsences"/>, the rule of the routes), and those they reported in another's place. A document opens to
/// its assignees by these parts alone (<c>DocumentVisibility</c>), so taking a person off a resolution, or calling it off,
/// closes it to them again.
/// </summary>
internal static class ResolutionParts
{
    /// <summary>
    /// The parts of a person in the resolutions that were given and not called off.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="userId">The person, who works here.</param>
    /// <param name="day">Today, in Kyiv time.</param>
    /// <returns>The parts.</returns>
    public static IQueryable<ResolutionAssignee> Of(OrganizationDbContext db, Guid userId, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(db);
        var absent = ActiveAbsences.On(db, day).Where(a => a.SubstituteId == userId).Select(static a => a.MemberId);

        // A union of sets, each found by its index; one condition with "or" read the parts of everybody.
        var mine = db.ResolutionAssignees.Where(a => a.UserId == userId).Select(static a => a.Id)
            .Union(db.ResolutionAssignees.Where(a => a.ReportedById == userId).Select(static a => a.Id))
            .Union(Awaited(db).Where(a => absent.Contains(a.UserId)).Select(static a => a.Id));
        return db.ResolutionAssignees.AsNoTracking()
            .Where(static a => a.Resolution!.State != ResolutionState.Cancelled && a.Resolution.State != ResolutionState.Draft)
            .Where(a => mine.Contains(a.Id));
    }

    /// <summary>
    /// The parts active resolutions wait for this person to report now: their own, and those of the absent colleagues they
    /// stand in for.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="userId">The person, who works here.</param>
    /// <param name="day">Today, in Kyiv time.</param>
    /// <returns>The parts.</returns>
    public static IQueryable<ResolutionAssignee> AwaitedFrom(OrganizationDbContext db, Guid userId, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(db);
        var absent = ActiveAbsences.On(db, day).Where(a => a.SubstituteId == userId).Select(static a => a.MemberId);
        return Awaited(db).Where(a => a.UserId == userId || absent.Contains(a.UserId));
    }

    /// <summary>
    /// The parts active resolutions wait for a report of.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <returns>The parts.</returns>
    public static IQueryable<ResolutionAssignee> Awaited(OrganizationDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.ResolutionAssignees.AsNoTracking()
            .Where(static a => a.Part != ResolutionPart.ForInformation
                && (a.State == ResolutionPartState.Pending || a.State == ResolutionPartState.Returned)
                && a.Resolution!.State == ResolutionState.Active);
    }
}
