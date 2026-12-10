using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;

namespace ODC.Modules.Communication.Chats.Domain;

/// <summary>
/// A person in a chat and how far they have read it.
/// </summary>
public sealed class ChatMember
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChatMember"/> class.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="userId">The person.</param>
    /// <param name="role">The role.</param>
    /// <param name="joinedAt">The moment of joining.</param>
    /// <param name="lastReadSequence">The number of the last message the person has read.</param>
    internal ChatMember(Guid chatId, Guid userId, ChatMemberRole role, DateTimeOffset joinedAt, long lastReadSequence = 0)
    {
        ChatId = chatId;
        UserId = userId;
        Role = role;
        JoinedAt = joinedAt;
        LastReadSequence = lastReadSequence;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatMember"/> class for EF Core materialization.
    /// </summary>
    private ChatMember()
    {
    }

    /// <summary>
    /// Gets the chat.
    /// </summary>
    public Guid ChatId { get; private set; }

    /// <summary>
    /// Gets the person.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the person.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets the role.
    /// </summary>
    public ChatMemberRole Role { get; private set; }

    /// <summary>
    /// Gets the moment of joining: the last one, when a one-to-one chat let the person back in (<see cref="Return"/>).
    /// A departure announced late leaves alone what the person joined after it (review R2-Q04).
    /// </summary>
    public DateTimeOffset JoinedAt { get; private set; }

    /// <summary>
    /// Gets the number of the last message the person has read (reading progress: not audited).
    /// </summary>
    [AuditIgnore]
    public long LastReadSequence { get; private set; }

    /// <summary>
    /// Gets the number of the last message the person cleared from their history (0 when nothing was cleared): older
    /// messages are no longer shown to them, and a one-to-one chat leaves their list until a newer message arrives.
    /// </summary>
    public long ClearedSequence { get; private set; }

    /// <summary>
    /// Gets when the person left the organization while in this one-to-one chat (null while they take part). A person
    /// who left reads and receives nothing of it (a query filter leaves them out everywhere); the other person keeps the
    /// chat as history and sees them as gone.
    /// </summary>
    public DateTimeOffset? LeftAt { get; private set; }

    /// <summary>
    /// Clears the history for this person up to the newest message, which also counts as read.
    /// </summary>
    /// <param name="lastSequence">The number of the newest message of the chat.</param>
    public void ClearHistory(long lastSequence)
    {
        ClearedSequence = Math.Max(ClearedSequence, lastSequence);
        MarkRead(lastSequence);
    }

    /// <summary>
    /// Moves the read position forward (never back: another tab may have read further).
    /// </summary>
    /// <param name="sequence">The number of the last read message.</param>
    /// <returns><see langword="true"/> when the position moved.</returns>
    public bool MarkRead(long sequence)
    {
        if (sequence <= LastReadSequence)
        {
            return false;
        }

        LastReadSequence = sequence;
        return true;
    }

    /// <summary>
    /// Takes the person out of the chat because they left the organization (their messages stay).
    /// </summary>
    /// <param name="moment">When they left.</param>
    public void Leave(DateTimeOffset moment) => LeftAt ??= moment;

    /// <summary>
    /// Brings the person back into the chat (a member of the organization opened the conversation again): they join it
    /// anew at that moment.
    /// </summary>
    /// <param name="moment">When they were let back in.</param>
    public void Return(DateTimeOffset moment)
    {
        LeftAt = null;
        JoinedAt = moment;
    }

    /// <summary>
    /// Makes the member the owner of the chat.
    /// </summary>
    internal void MakeOwner() => Role = ChatMemberRole.Owner;
}
