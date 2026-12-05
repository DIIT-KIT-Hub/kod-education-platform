using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Infrastructure.Tenancy;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.Chats;

/// <summary>
/// The chats of the current user in all their organizations, the latest activity first, with the unread count and the
/// last message.
/// </summary>
public static class ListChats
{
    /// <summary>
    /// The request.
    /// </summary>
    [RequirePermission(Permissions.Chats.Use)]
    public sealed record Query : IQuery<IReadOnlyList<ChatSummary>>;

    /// <summary>
    /// Handles the request.
    /// </summary>
    /// <param name="across">Reads the user's organizations.</param>
    /// <param name="room">The shared chat rules.</param>
    internal sealed class Handler(IAcrossOrganizations across, ChatRoom room) : IRequestHandler<Query, IReadOnlyList<ChatSummary>>
    {
        /// <inheritdoc />
        public async Task<IReadOnlyList<ChatSummary>> HandleAsync(Query request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (room.Me is not { } me)
            {
                return [];
            }

            var parts = await across.GatherAsync(me, db => ReadAsync(db, me, cancellationToken), cancellationToken);
            return parts
                .SelectMany(static p => p.Value.Select(c => c with { OrganizationId = p.Organization.Id, OrganizationCode = p.Organization.Code }))
                .OrderByDescending(static c => c.LastActivityAt)
                .Take(ChatRoom.MaxChats)
                .ToList();
        }

        /// <summary>
        /// Reads the chats of a person in one organization.
        /// </summary>
        /// <param name="db">The organization's database.</param>
        /// <param name="me">The person.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The chats, the latest activity first.</returns>
        private static async Task<List<ChatSummary>> ReadAsync(OrganizationDbContext db, Guid me, CancellationToken cancellationToken)
        {
            // A one-to-one chat appears for the other person with its first message, and leaves the list of a person who
            // deleted it for themselves until a newer message arrives.
            var rows = await (
                    from m in db.ChatMembers
                    where m.UserId == me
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
                        m.LastReadSequence,
                        MemberCount = db.Set<ChatMember>().Count(x => x.ChatId == c.Id),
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
                            .Select(static x => new ChatRoom.PersonRow(x.UserId, x.User!.LastName, x.User.FirstName, x.User.MiddleName, x.User.PhotoId))
                            .ToList(),
                        Last = db.Set<ChatMessage>()
                            .Where(x => x.ChatId == c.Id
                                && x.Sequence > m.ClearedSequence
                                && !db.Set<HiddenChatMessage>().Any(h => h.MessageId == x.Id && h.UserId == me))
                            .OrderByDescending(static x => x.Sequence)
                            .Select(static x => new
                            {
                                Author = new ChatRoom.PersonRow(x.AuthorId, x.Author!.LastName, x.Author.FirstName, x.Author.MiddleName, x.Author.PhotoId),
                                x.Kind,
                                x.Event,
                                Text = x.Text.Length > ChatRoom.PreviewLength ? x.Text.Substring(0, ChatRoom.PreviewLength) : x.Text,
                                x.IsDeleted,
                                Attachments = x.Attachments.Count,
                                x.CreatedAt,
                            })
                            .FirstOrDefault(),
                    })
                .AsNoTracking()
                .Take(ChatRoom.MaxChats)
                .ToListAsync(cancellationToken);

            return rows.ConvertAll(static r => new ChatSummary(
                r.Id,
                r.Kind,
                r.Title,
                r.Members.ConvertAll(static p => p.ToRef()),
                r.MemberCount,
                r.Last is { } last ? new ChatPreview(last.Author.ToRef(), last.Kind, last.Event, last.Text, last.IsDeleted, last.Attachments, last.CreatedAt) : null,
                r.LastActivityAt,
                r.LastSequence,
                r.LastReadSequence,
                r.Unread,
                Guid.Empty,
                string.Empty));
        }
    }

    /// <summary>
    /// The HTTP side of the slice.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api)
        {
            ChatRoom.MapChats(api).MapGet(string.Empty, HandleAsync);
        }

        /// <summary>
        /// Lists the chats of the current user.
        /// </summary>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The chats.</returns>
        private static async Task<Ok<IReadOnlyList<ChatSummary>>> HandleAsync(IRequestHandler<Query, IReadOnlyList<ChatSummary>> handler, CancellationToken cancellationToken)
            => TypedResults.Ok(await handler.HandleAsync(new Query(), cancellationToken));
    }
}
