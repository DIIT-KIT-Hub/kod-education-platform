using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Communication.PublicApi;

/// <summary>
/// The chats of deal rooms, changed in the unit of work of the room. The row of the chat is locked before it is read, so a
/// message sent at the same moment takes the number before the note of the change or after it, and neither save is lost.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="room">The shared chat rules.</param>
/// <param name="events">Tells the open pages.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RoomChats(OrganizationDbContext db, ChatService room, IChatEvents events, TimeProvider timeProvider) : IRoomChats
{
    /// <inheritdoc />
    public Guid Create(Guid roomId, Guid creatorId, string title)
    {
        var chat = Chat.ForRoom(roomId, creatorId, title, timeProvider.GetUtcNow());
        db.Chats.Add(chat);
        AddNote(chat, creatorId, ChatEvent.Created, chat.Title);
        return chat.Id;
    }

    /// <inheritdoc />
    public async Task RenameAsync(Guid chatId, Guid actorId, string title, CancellationToken cancellationToken)
    {
        if (await FindAsync(chatId, cancellationToken) is { } chat)
        {
            chat.Rename(title);
            AddNote(chat, actorId, ChatEvent.Renamed, chat.Title);
        }
    }

    /// <inheritdoc />
    public async Task AddMembersAsync(Guid chatId, Guid actorId, IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
    {
        if (await FindAsync(chatId, cancellationToken) is { } chat && chat.AddMembers(people, timeProvider.GetUtcNow()) is { Count: > 0 } added)
        {
            AddNote(chat, actorId, ChatEvent.MembersAdded, await room.GetNamesAsync(added, cancellationToken));
        }
    }

    /// <inheritdoc />
    public async Task RemoveMembersAsync(Guid chatId, Guid actorId, IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
    {
        if (await FindAsync(chatId, cancellationToken) is not { } chat || chat.RemoveFromRoom(people) is not { Count: > 0 } removed)
        {
            return;
        }

        if (removed.All(id => id == actorId))
        {
            AddNote(chat, actorId, ChatEvent.MemberLeft, null);
            return;
        }

        AddNote(chat, actorId, ChatEvent.MemberRemoved, await room.GetNamesAsync(removed, cancellationToken));
    }

    /// <inheritdoc />
    public async Task SetClosedAsync(Guid chatId, bool closed, CancellationToken cancellationToken)
    {
        if (await FindAsync(chatId, cancellationToken) is { } chat)
        {
            chat.SetClosed(closed);
        }
    }

    /// <inheritdoc />
    public async Task AnnounceAsync(Guid chatId, IReadOnlyCollection<Guid> newcomers, IReadOnlyCollection<Guid> removed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(removed);
        var told = await room.GetAudienceAsync(chatId, cancellationToken, newcomers);
        if (removed.Count > 0)
        {
            events.ChatRemoved(removed, chatId);
        }

        events.ChatChanged(told, chatId);
        var newest = await room.GetMessagesAsync(db.ChatMessages.Where(m => m.ChatId == chatId).OrderByDescending(static m => m.Sequence).Take(1), null, cancellationToken);
        if (newest.Count > 0)
        {
            events.MessageAdded(told, newest[0]);
        }
    }

    /// <summary>
    /// Adds the system note of a change.
    /// </summary>
    /// <param name="chat">The tracked chat.</param>
    /// <param name="actorId">Who made the change.</param>
    /// <param name="what">What happened.</param>
    /// <param name="details">The title, or the names of the people concerned.</param>
    private void AddNote(Chat chat, Guid actorId, ChatEvent what, string? details)
    {
        var note = new ChatMessage(chat.Id, chat.NextSequence(timeProvider.GetUtcNow()), actorId, what, details);
        db.ChatMessages.Add(note);
        chat.MemberOf(actorId)?.MarkRead(note.Sequence);
    }

    /// <summary>
    /// Locks the chat of a room until the end of the transaction and loads it.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tracked chat with its members, or <see langword="null"/>.</returns>
    private async Task<Chat?> FindAsync(Guid chatId, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlAsync($"SELECT id FROM chats WHERE id = {chatId} FOR NO KEY UPDATE", cancellationToken);
        return await db.Chats.Include(static c => c.Members).FirstOrDefaultAsync(c => c.Id == chatId && c.DealRoomId != null, cancellationToken);
    }
}
