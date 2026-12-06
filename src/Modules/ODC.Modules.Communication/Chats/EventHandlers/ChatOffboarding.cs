using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Communication.Chats.EventHandlers;

/// <summary>
/// Lets a person who left the organization go from its group chats, as if they had left each one themselves (the
/// members see the note; the last member leaving deletes the chat). Their one-to-one chats stay for the other person,
/// and without the permission to use chats there they open none of them.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="room">The shared chat rules.</param>
internal sealed class ChatOffboarding(OrganizationDbContext db, ChatService room) : IDomainEventHandler<LeftOrganization>
{
    /// <inheritdoc />
    public async Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var person = domainEvent.UserId;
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

            await room.UpdateChatAsAsync(
                chatId,
                person,
                static (chat, actor) =>
                {
                    chat.RemoveMember(actor, actor);
                    return Task.FromResult<ChatService.ChatChange?>(new ChatService.ChatChange(ChatEvent.MemberLeft, null, [actor]));
                },
                cancellationToken);
        }
    }
}
