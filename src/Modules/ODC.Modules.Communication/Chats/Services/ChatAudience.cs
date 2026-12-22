using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Communication.Chats.Services;

/// <summary>
/// Who is told of a chat's changes: the one rule of the live events and of the notifications (audit OBJ-02). A member of
/// the chat hears of it only while they could open it: an active person who holds <c>chats.use</c> in the organization, a
/// guest let in there who holds it in an organization of theirs, or a platform administrator. Someone whose right was
/// taken away stays a member, so the chats come back with the right.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (the roles).</param>
/// <param name="participants">The guests of the organization.</param>
internal sealed class ChatAudience(OrganizationDbContext db, Catalog catalog, ExternalParticipants participants)
{
    /// <summary>
    /// Lists the members of a chat who hear of it (a few reads, whatever their number).
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="newcomers">The people the current request let in: checked by it already, while a guest's admission is
    /// recorded only once the request succeeded.</param>
    /// <returns>Their identifiers.</returns>
    public async Task<List<Guid>> GetAsync(Guid chatId, CancellationToken cancellationToken, IReadOnlyCollection<Guid>? newcomers = null)
    {
        var members = await db.ChatMembers
            .Where(m => m.ChatId == chatId && db.Members.Any(u => u.Id == m.UserId && u.IsActive))
            .Select(static m => m.UserId)
            .ToListAsync(cancellationToken);
        var heard = await (await db.GetMembersWithAsync(catalog, Permissions.Chats.Use, cancellationToken))
            .Where(u => members.Contains(u.Id) && u.Positions.Any())
            .Select(static u => u.Id)
            .ToListAsync(cancellationToken);
        heard.AddRange(members.Intersect(newcomers ?? []).Except(heard).ToList());
        var others = members.Except(heard).ToList();
        if (others.Count > 0)
        {
            heard.AddRange(await participants.FindHoldersAsync(others, Permissions.Chats.Use, cancellationToken));
        }

        return heard;
    }
}
