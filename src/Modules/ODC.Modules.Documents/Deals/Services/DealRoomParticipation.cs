using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// The people of the deal rooms: whoever is in one was let in by a member, and of a person who left the organization only
/// since they left. Whoever is out of every room is still known there (the timeline names them).
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class DealRoomParticipation(OrganizationDbContext db) : IParticipationEvidence
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, bool>> FindAsync(IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
    {
        var ids = people.ToList();
        var places = await db.DealRoomMembers.AsNoTracking()
            .Where(m => ids.Contains(m.UserId))
            .Select(m => new
            {
                m.UserId,
                Admitted = m.LeftAt == null && !db.Members.Any(p => p.Id == m.UserId && p.LeftAt != null && p.LeftAt >= m.JoinedAt),
            })
            .Distinct()
            .ToListAsync(cancellationToken);
        return places.GroupBy(static p => p.UserId).ToDictionary(static g => g.Key, static g => g.Any(static p => p.Admitted));
    }
}
