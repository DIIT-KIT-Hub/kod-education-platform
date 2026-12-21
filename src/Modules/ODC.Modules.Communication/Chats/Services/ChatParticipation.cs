using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.Communication.Chats.Services;

/// <summary>
/// The members of the organization's chats: let in by a member (one who left is not counted: the query filter).
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ChatParticipation(OrganizationDbContext db) : IParticipationEvidence
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, bool>> FindAsync(IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
    {
        var ids = people.ToList();
        var members = await db.Set<ChatMember>().AsNoTracking()
            .Where(m => ids.Contains(m.UserId))
            .Select(static m => m.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return members.ToDictionary(static id => id, static _ => true);
    }
}
