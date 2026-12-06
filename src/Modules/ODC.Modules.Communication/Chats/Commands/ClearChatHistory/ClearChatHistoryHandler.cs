using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.ClearChatHistory;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="events">Delivers changes to the members' pages.</param>
/// <param name="domainEvents">Raises what the user has seen (their notifications about it are done).</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class ClearChatHistoryHandler(OrganizationDbContext db, IChatEvents events, DomainEvents domainEvents, ChatService room) : IRequestHandler<ClearChatHistoryCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ClearChatHistoryCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        if (room.Me is not { } me)
        {
            return ChatService.NotFound();
        }

        var member = await db.ChatMembers.FirstOrDefaultAsync(m => m.ChatId == chatId && m.UserId == me, cancellationToken);
        if (member is null)
        {
            return ChatService.NotFound();
        }

        // A message sent meanwhile takes a newer number and stays visible.
        var last = await db.Chats.Where(c => c.Id == chatId).Select(static c => c.LastSequence).FirstAsync(cancellationToken);
        var read = member.LastReadSequence;
        member.ClearHistory(last);

        // Messages hidden one by one are all behind the cleared position now.
        db.HiddenChatMessages.RemoveRange(await db.HiddenChatMessages.Where(h => h.ChatId == chatId && h.UserId == me).ToListAsync(cancellationToken));
        await db.SaveChangesAsync(cancellationToken);

        events.HistoryCleared([me], chatId);
        if (member.LastReadSequence > read)
        {
            events.Read(await room.GetMemberIdsAsync(chatId, cancellationToken), chatId, me, member.LastReadSequence);
        }

        domainEvents.Raise(new ItemSeen(me, chatId));
        return Result.Success();
    }
}
