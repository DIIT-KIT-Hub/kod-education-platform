using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// Whether the current user carries out an appeal that is not closed, or stands in today for the absent executor of an open
/// one: whoever holds no permission over the appeals reaches them only so (<see cref="AppealReader.CarriedOut"/>).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="visibility">Whether they are a guest, whom no appeal is shown.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AppealDuties(OrganizationDbContext db, ICurrentUser currentUser, DocumentVisibility visibility, TimeProvider timeProvider) : IPersonalDuties
{
    /// <summary>
    /// The code of the work.
    /// </summary>
    public const string DutyCode = "appeals";

    /// <inheritdoc />
    public string Code => DutyCode;

    /// <inheritdoc />
    public async Task<bool> HasAnyAsync(CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me || visibility.IsGuest || !currentUser.Has(Permissions.Documents.View))
        {
            return false;
        }

        if (await db.Appeals.AnyAsync(a => a.ExecutorId == me && a.ClosedAt == null, cancellationToken))
        {
            return true;
        }

        var absent = ActiveAbsences.On(db, DeadlineRules.DayOf(timeProvider.GetUtcNow())).Where(a => a.SubstituteId == me).Select(static a => a.MemberId);
        return await db.Appeals.AnyAsync(a => a.ExecutorId != null && absent.Contains(a.ExecutorId.Value) && a.ClosedAt == null && a.State != AppealState.Answered, cancellationToken);
    }
}
