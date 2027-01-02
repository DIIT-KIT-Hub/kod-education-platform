using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;

namespace ODC.Modules.Communication.Chats.Queries.ListChats;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="across">Reads the user's organizations.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class ListChatsHandler(IAcrossOrganizations across, ChatService room) : IRequestHandler<ListChatsQuery, IReadOnlyList<ChatSummaryDto>>
{
    /// <summary>
    /// The largest number of chats in the list.
    /// </summary>
    private const int MaxChats = 500;

    /// <summary>
    /// The length of the text of the last message in the list.
    /// </summary>
    private const int PreviewLength = 160;

    /// <inheritdoc />
    public async Task<IReadOnlyList<ChatSummaryDto>> HandleAsync(ListChatsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (room.Me is not { } me)
        {
            return [];
        }

        var parts = await across.ReadEachAsync(me, db => ReadAsync(db, me, cancellationToken), cancellationToken);
        return parts
            .SelectMany(static p => p.Value.Select(c => c with { OrganizationId = p.Organization.Id, OrganizationCode = p.Organization.Code }))
            .OrderByDescending(static c => c.LastActivityAt)
            .Take(MaxChats)
            .ToList();
    }

    /// <summary>
    /// Reads the chats of a person in one organization.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="me">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The chats, the latest activity first.</returns>
    private static async Task<List<ChatSummaryDto>> ReadAsync(OrganizationDbContext db, Guid me, CancellationToken cancellationToken)
    {
        // A one-to-one chat appears for the other person with its first message, and leaves the list of a person who
        // deleted it for themselves until a newer message arrives. The query reads people who left the organization on
        // purpose (the other person of such a chat is still shown), so it leaves out the chats this person left itself.
        var rows = await (
                from m in db.ChatMembers.IgnoreQueryFilters()
                where m.UserId == me && m.LeftAt == null
                join c in db.Chats on m.ChatId equals c.Id
                where c.Kind == ChatKind.Group || c.LastSequence > 0 || c.CreatedById == me
                where c.Kind == ChatKind.Group || m.ClearedSequence == 0 || c.LastSequence > m.ClearedSequence
                orderby c.LastActivityAt descending
                select new
                {
                    c.Id,
                    c.Kind,
                    c.Title,
                    c.LastSequence,
                    c.LastActivityAt,
                    c.DealRoomId,
                    m.LastReadSequence,
                    MemberCount = db.Set<ChatMember>().Count(x => x.ChatId == c.Id && x.LeftAt == null),
                    Unread = db.Set<ChatMessage>().Count(x => x.ChatId == c.Id
                        && x.Sequence > m.LastReadSequence
                        && x.AuthorId != me
                        && x.Kind == ChatMessageKind.Text
                        && !x.IsDeleted
                        && !db.Set<HiddenChatMessage>().Any(h => h.MessageId == x.Id && h.UserId == me)),
                    Members = db.Set<ChatMember>()
                        .Where(x => x.ChatId == c.Id && x.UserId != me)
                        .OrderBy(static x => x.JoinedAt)
                        .Take(4)
                        .Select(static x => new ChatService.PersonRow(x.UserId, x.User!.LastName, x.User.FirstName, x.User.MiddleName, x.User.PhotoId))
                        .ToList(),
                    Last = db.Set<ChatMessage>()
                        .Where(x => x.ChatId == c.Id
                            && x.Sequence > m.ClearedSequence
                            && !db.Set<HiddenChatMessage>().Any(h => h.MessageId == x.Id && h.UserId == me))
                        .OrderByDescending(static x => x.Sequence)
                        .Select(static x => new
                        {
                            Author = new ChatService.PersonRow(x.AuthorId, x.Author!.LastName, x.Author.FirstName, x.Author.MiddleName, x.Author.PhotoId),
                            x.Kind,
                            x.Event,
                            Text = x.Text.Length > PreviewLength ? x.Text.Substring(0, PreviewLength) : x.Text,
                            x.IsDeleted,
                            Attachments = x.Attachments.Count,
                            x.CreatedAt,
                        })
                        .FirstOrDefault(),
                })
            .AsNoTracking()
            .Take(MaxChats)
            .ToListAsync(cancellationToken);

        return rows.ConvertAll(static r => new ChatSummaryDto(
            r.Id,
            r.Kind,
            r.Title,
            r.Members.ConvertAll(static p => p.ToRef()),
            r.MemberCount,
            r.Last is { } last ? new ChatPreviewDto(last.Author.ToRef(), last.Kind, last.Event, last.Text, last.IsDeleted, last.Attachments, last.CreatedAt) : null,
            r.LastActivityAt,
            r.LastSequence,
            r.LastReadSequence,
            r.Unread,
            Guid.Empty,
            string.Empty,
            r.DealRoomId));
    }
}
