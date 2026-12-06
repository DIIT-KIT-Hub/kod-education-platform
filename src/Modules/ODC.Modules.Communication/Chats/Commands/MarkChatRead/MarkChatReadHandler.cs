using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Commands.MarkChatRead;

/// <summary>
/// Handles the request.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="events">Delivers changes to the members' pages.</param>
/// <param name="domainEvents">Raises what the user has seen (their notifications about it are done).</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class MarkChatReadHandler(OrganizationDbContext db, IChatEvents events, DomainEvents domainEvents, ChatService room) : IRequestHandler<MarkChatReadCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(MarkChatReadCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var chatId = request.ChatId;
        var sequence = request.Sequence;
        if (room.Me is not { } me)
        {
            return ChatService.NotFound();
        }

        var member = await db.ChatMembers.FirstOrDefaultAsync(m => m.ChatId == chatId && m.UserId == me, cancellationToken);
        if (member is null)
        {
            return ChatService.NotFound();
        }

        var last = await db.Chats.Where(c => c.Id == chatId).Select(static c => c.LastSequence).FirstAsync(cancellationToken);
        if (member.MarkRead(Math.Min(sequence, last)))
        {
            await db.SaveChangesAsync(cancellationToken);
            events.Read(await room.GetMemberIdsAsync(chatId, cancellationToken), chatId, me, member.LastReadSequence);
        }

        // Read to the end: the notification about the chat is done.
        if (member.LastReadSequence >= last)
        {
            domainEvents.Raise(new ItemSeen(me, chatId));
        }

        return Result.Success();
    }
}
