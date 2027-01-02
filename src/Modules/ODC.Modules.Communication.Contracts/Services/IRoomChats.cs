namespace ODC.Modules.Communication.Contracts.Services;

/// <summary>
/// The chats of deal rooms. A room has one chat, whose title and members are the room's: in the chat itself nobody renames,
/// leaves or deletes it, nor lets anybody in. Every change here is made in the unit of work of the caller (the database of
/// the organization, an open transaction) and saved with the change of the room; <see cref="AnnounceAsync"/> tells the open
/// pages once that is saved.
/// </summary>
public interface IRoomChats
{
    /// <summary>
    /// Creates the chat of a new room with the person who made it.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="creatorId">Who made the room.</param>
    /// <param name="title">The name of the room.</param>
    /// <returns>The chat.</returns>
    Guid Create(Guid roomId, Guid creatorId, string title);

    /// <summary>
    /// Renames the chat with its room.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="actorId">Who renamed the room.</param>
    /// <param name="title">The new name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task RenameAsync(Guid chatId, Guid actorId, string title, CancellationToken cancellationToken);

    /// <summary>
    /// Adds people the room let in; those who are in the chat already are skipped.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="actorId">Who added them.</param>
    /// <param name="people">The people, whose profiles are in the organization already.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task AddMembersAsync(Guid chatId, Guid actorId, IReadOnlyCollection<Guid> people, CancellationToken cancellationToken);

    /// <summary>
    /// Takes people out with the room; those who are not in the chat are skipped.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="actorId">Who took them out; the person themselves when they left.</param>
    /// <param name="people">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task RemoveMembersAsync(Guid chatId, Guid actorId, IReadOnlyCollection<Guid> people, CancellationToken cancellationToken);

    /// <summary>
    /// Stops new messages while the room is closed, or lets them on again. What was written stays.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="closed">Whether the room is closed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task SetClosedAsync(Guid chatId, bool closed, CancellationToken cancellationToken);

    /// <summary>
    /// Tells the open pages of a change that was saved.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="newcomers">The people the current request let in.</param>
    /// <param name="removed">The people no longer in the chat.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task AnnounceAsync(Guid chatId, IReadOnlyCollection<Guid> newcomers, IReadOnlyCollection<Guid> removed, CancellationToken cancellationToken);
}
