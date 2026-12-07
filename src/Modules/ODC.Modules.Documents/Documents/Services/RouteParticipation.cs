using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// The signers of the organization's documents: a person on a route was let in by a member.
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
            .Select(static s => s.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return signers.ToDictionary(static id => id, static _ => true);
    }
}
