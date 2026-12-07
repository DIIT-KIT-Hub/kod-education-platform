using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.News.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.Communication.Chats.Services;

/// <summary>
/// The members of the organization's chats (let in by a member; one who left is not counted: the query filter) and the
/// readers who commented on or reacted to its news (known there, no admission).
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class ChatParticipation(OrganizationDbContext db) : IParticipationEvidence
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, bool>> FindAsync(IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
    {
        var ids = people.ToList();
        var found = (await db.Set<NewsComment>().AsNoTracking().Where(c => ids.Contains(c.AuthorId)).Select(static c => c.AuthorId)
                .Union(db.Set<NewsReaction>().AsNoTracking().Where(r => ids.Contains(r.UserId)).Select(static r => r.UserId))
                .ToListAsync(cancellationToken))
            .ToDictionary(static id => id, static _ => false);
        foreach (var member in await db.Set<ChatMember>().AsNoTracking().Where(m => ids.Contains(m.UserId)).Select(static m => m.UserId).Distinct().ToListAsync(cancellationToken))
        {
            found[member] = true;
        }

        return found;
    }
}
