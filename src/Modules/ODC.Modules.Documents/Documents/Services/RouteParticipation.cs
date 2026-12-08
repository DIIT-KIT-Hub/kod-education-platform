using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// The signers of the organization's documents: a person on a route was let in by a member — of a former member, only a
/// route they were put on after they left (what they signed as a member, or as a guest before they were hired, admits
/// them no more: review R2-T01). A person on older routes only is still known there (their name stays on the documents).
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class RouteParticipation(OrganizationDbContext db) : IParticipationEvidence
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, bool>> FindAsync(IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
    {
        var ids = people.ToList();
        var signers = await db.Set<DocumentSigner>().AsNoTracking()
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
