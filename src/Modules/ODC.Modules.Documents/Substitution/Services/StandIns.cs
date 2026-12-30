using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;

namespace ODC.Modules.Documents.Substitution.Services;

/// <summary>
/// The absent people a person stands in for today.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="time">The clock.</param>
internal sealed class StandIns(OrganizationDbContext db, TimeProvider time) : IStandIns
{
    /// <inheritdoc />
    public async Task<IReadOnlyCollection<Guid>> FindAsync(Guid userId, CancellationToken cancellationToken)
        => await ActiveAbsences.On(db, DeadlineRules.DayOf(time.GetUtcNow()))
            .Where(a => a.SubstituteId == userId)
            .Select(static a => a.MemberId)
            .ToListAsync(cancellationToken);
}
