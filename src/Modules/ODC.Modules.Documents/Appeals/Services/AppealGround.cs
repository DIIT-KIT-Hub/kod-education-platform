using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// The received documents an appeal opens: to its executor and, while the appeal is open, to whoever stands in for them
/// today. Once the personal data of the applicant is erased, the appeal opens nothing.
/// </summary>
internal static class AppealGround
{
    /// <summary>
    /// The documents the appeals of a person open to them.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="userId">The person.</param>
    /// <param name="today">Today, in Kyiv time.</param>
    /// <returns>The links of the documents.</returns>
    public static IQueryable<AppealFile> FilesOf(OrganizationDbContext db, Guid userId, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(db);
        var absent = ActiveAbsences.On(db, today).Where(a => a.SubstituteId == userId).Select(static a => a.MemberId);
        var kept = db.Appeals.Where(static a => a.ErasedAt == null);

        // A union of sets, each found by the index of the executors; one condition with "or" read every appeal.
        var opened = kept.Where(a => a.ExecutorId == userId).Select(static a => a.Id)
            .Union(kept
                .Where(a => a.ClosedAt == null && a.State != AppealState.Answered && a.ExecutorId != null && absent.Contains(a.ExecutorId.Value))
                .Select(static a => a.Id));
        return db.AppealFiles.Where(f => opened.Contains(f.AppealId));
    }
}
