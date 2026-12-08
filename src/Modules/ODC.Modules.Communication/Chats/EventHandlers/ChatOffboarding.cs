using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.EventHandlers;

/// <summary>
/// Lets a person who left the organization go from its group chats, as if they had left each one themselves (the
/// members see the note; the last member leaving deletes the chat), and from its one-to-one chats: those stay for the
/// other person as history, while the person who left reads and receives nothing of them, even as a guest let in later
/// (<see cref="ChatMember.LeftAt"/>), until a member opens the conversation with them again. A second delivery finds
/// nothing left to do.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="room">The shared chat rules.</param>
/// <param name="events">Tells the open pages.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ChatOffboarding(OrganizationDbContext db, ChatService room, IChatEvents events, TimeProvider timeProvider) : IDomainEventHandler<LeftOrganization>
{
    /// <inheritdoc />
    public async Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var person = domainEvent.UserId;
        await LeaveDirectChatsAsync(person, cancellationToken);
        var chats = await db.Chats
            .Where(c => c.Kind == ChatKind.Group && c.Members.Any(m => m.UserId == person))
            .Select(static c => c.Id)
            .ToListAsync(cancellationToken);

        foreach (var chatId in chats)
        {
            var members = await room.GetMemberIdsAsync(chatId, cancellationToken);
            if (members.Count == 1)
            {
                await room.DeleteChatAsync(await db.Chats.FirstAsync(c => c.Id == chatId, cancellationToken), [person], cancellationToken);
                continue;
            }

            var left = await room.UpdateChatAsAsync(
                chatId,
                person,
                static (chat, actor) =>
                {
                    chat.RemoveMember(actor, actor);
                    return Task.FromResult<ChatService.ChatChange?>(new ChatService.ChatChange(ChatEvent.MemberLeft, null, [actor]));
                },
                cancellationToken);

            // Gone already (another delivery, the person left the chat meanwhile) is done; any other refusal is a failed
            // attempt the outbox logs and tries again, never a person quietly left reading the chat.
            if (left.Error is { Type: not ErrorType.NotFound } refused)
            {
                throw new InvalidOperationException($"Chat {chatId} refused to let a person who left the organization go: {refused.Code}.");
            }
        }
    }

    /// <summary>
    /// Takes the person out of their one-to-one chats in the organization.
    /// </summary>
    /// <param name="person">The person who left.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task LeaveDirectChatsAsync(Guid person, CancellationToken cancellationToken)
    {
        var direct = await db.ChatMembers
            .Where(m => m.UserId == person && db.Set<Chat>().Any(c => c.Id == m.ChatId && c.Kind == ChatKind.Direct))
            .ToListAsync(cancellationToken);
        if (direct.Count == 0)
        {
            return;
        }

        var moment = timeProvider.GetUtcNow();
        foreach (var member in direct)
        {
            member.Leave(moment);
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var member in direct)
        {
            events.ChatRemoved([person], member.ChatId);
            events.ChatChanged(await room.GetMemberIdsAsync(member.ChatId, cancellationToken), member.ChatId);
        }
    }
}
