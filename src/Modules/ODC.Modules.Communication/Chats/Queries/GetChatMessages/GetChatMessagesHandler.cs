using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Queries.GetChatMessages;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class GetChatMessagesHandler(OrganizationDbContext db, ChatService room) : IRequestHandler<GetChatMessagesQuery, Result<ChatMessagePageDto>>
{
    /// <summary>
    /// The largest page a client may ask for.
    /// </summary>
    private const int MaxLimit = 100;

    /// <inheritdoc />
    public async Task<Result<ChatMessagePageDto>> HandleAsync(GetChatMessagesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var before = request.Before;
        var after = request.After;
        var limit = request.Limit;
        if (room.Me is not { } me)
        {
            return ChatService.NotFound();
        }

        var chat = await (
                from m in db.ChatMembers
                where m.ChatId == chatId && m.UserId == me
                join c in db.Chats on m.ChatId equals c.Id
                select new { c.LastSequence, m.ClearedSequence })
            .FirstOrDefaultAsync(cancellationToken);
        if (chat is null)
        {
            return ChatService.NotFound();
        }

        limit = Math.Clamp(limit, 1, MaxLimit);
        var messages = db.ChatMessages.Where(m => m.ChatId == chatId && m.Sequence > chat.ClearedSequence);
        List<ChatMessageDto> page;
        if (before is null && after is { } from)
        {
            page = await room.GetMessagesAsync(messages.Where(m => m.Sequence > from).OrderBy(static m => m.Sequence).Take(limit + 1), me, cancellationToken);
        }
        else
        {
            var upTo = before ?? long.MaxValue;
            page = await room.GetMessagesAsync(messages.Where(m => m.Sequence < upTo).OrderByDescending(static m => m.Sequence).Take(limit + 1), me, cancellationToken);
        }

        var hasMore = page.Count > limit;
        var ordered = page.OrderBy(static m => m.Sequence).ToList();
        if (hasMore)
        {
            // The extra message only tells that more exist: drop it at the far end of the requested direction.
            ordered.RemoveAt(before is null && after is not null ? ordered.Count - 1 : 0);
        }

        return new ChatMessagePageDto(ordered, hasMore, chat.LastSequence);
    }
}
