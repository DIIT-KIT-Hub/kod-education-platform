using ODC.Modules.Communication.Chats.Domain;
using ODC.SharedKernel;

namespace ODC.UnitTests.Modules.Communication;

/// <summary>
/// The rules of the chat aggregate without a database: membership and ownership of group chats.
/// </summary>
public sealed class ChatDomainTests
{
    /// <summary>
    /// The moment the chat is created.
    /// </summary>
    private static readonly DateTimeOffset Created = new(2026, 10, 25, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void When_the_owner_leaves_the_longest_member_becomes_the_owner()
    {
        var (owner, first, later) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var chat = Chat.Group(owner, "Група", [first], Created);
        chat.AddMembers([later], Created.AddDays(1));

        chat.RemoveMember(owner, owner);

        Assert.Equal(ChatMemberRole.Owner, Role(chat, first));
        Assert.Equal(ChatMemberRole.Member, Role(chat, later));
        Assert.Single(chat.Members, static m => m.Role == ChatMemberRole.Owner);
    }

    [Fact]
    public void A_member_leaving_keeps_the_owner()
    {
        var (owner, first, later) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var chat = Chat.Group(owner, null, [first, later], Created);

        chat.RemoveMember(first, first);

        Assert.Equal(ChatMemberRole.Owner, Role(chat, owner));
        Assert.Equal(ChatMemberRole.Member, Role(chat, later));
    }

    [Fact]
    public void Only_the_owner_removes_others()
    {
        var (owner, first, later) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var chat = Chat.Group(owner, null, [first, later], Created);

        Assert.Throws<DomainException>(() => chat.RemoveMember(first, later));
        chat.RemoveMember(owner, later);

        Assert.Equal([owner, first], chat.Members.Select(static m => m.UserId).Order());
    }

    /// <summary>
    /// The role of a person in a chat.
    /// </summary>
    /// <param name="chat">The chat.</param>
    /// <param name="userId">The person.</param>
    /// <returns>The role.</returns>
    private static ChatMemberRole Role(Chat chat, Guid userId) => chat.Members.Single(m => m.UserId == userId).Role;
}
