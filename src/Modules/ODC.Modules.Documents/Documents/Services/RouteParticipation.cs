using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// The participants of the documents sent along their routes (<see cref="DocumentVisibility.SentRoutes"/>): a person on a route was
/// let in by a member — a draft that only names them lets nobody in and says nothing of them (audit finding OBJ-09) —; of
/// a former member, only a route they were put on after they left (what they signed as a member, or as a guest before they were hired, admits
/// them no more: review R2-T01). A person on older routes only is still known there (their name stays on the documents).
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class RouteParticipation(OrganizationDbContext db) : IParticipationEvidence
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, bool>> FindAsync(IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
    {
        var ids = people.ToList();
        var signers = await DocumentVisibility.SentRoutes(db)
            .Where(s => ids.Contains(s.UserId))
            .Select(s => new
            {
                s.UserId,
                Admitted = !db.Members.Any(m => m.Id == s.UserId && m.LeftAt != null && m.LeftAt >= s.AdmittedAt),
            })
            .Distinct()
            .ToListAsync(cancellationToken);
        return signers.GroupBy(static s => s.UserId).ToDictionary(static g => g.Key, static g => g.Any(static s => s.Admitted));
    }
}
