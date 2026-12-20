using ODC.Modules.Communication.Chats.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Communication.UnitTests.Chats;

/// <summary>
/// The rules of the chat aggregate without a database: direct and group chats, their members and ownership.
/// </summary>
public sealed class ChatDomainTests
{
    /// <summary>
    /// The moment the chat is created.
    /// </summary>
    private static readonly DateTimeOffset Created = new(2026, 10, 25, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_direct_chat_joins_two_people_under_one_key_whoever_starts_it()
    {
        var (first, second) = (Guid.CreateVersion7(), Guid.CreateVersion7());

        var chat = Chat.Direct(first, second, Created);

        Assert.Equal(ChatKind.Direct, chat.Kind);
        Assert.Equal(chat.DirectKey, Chat.Direct(second, first, Created).DirectKey);
        Assert.All(chat.Members, static m => Assert.Equal(ChatMemberRole.Member, m.Role));
        Assert.Equal(new[] { first, second }.Order(), chat.Members.Select(static m => m.UserId).Order());
    }

    [Fact]
    public void Nobody_starts_a_chat_with_themself()
    {
        var person = Guid.CreateVersion7();

        var failure = Assert.Throws<DomainException>(() => Chat.Direct(person, person, Created));

        Assert.Equal("Не можна почати чат із самим собою.", failure.Message);
    }

    [Fact]
    public void A_group_has_its_creator_as_the_owner_and_each_member_once()
    {
        var (owner, member) = (Guid.CreateVersion7(), Guid.CreateVersion7());

        var chat = Chat.Group(owner, "  Нарада  ", [member, member, owner], Created);

        Assert.Equal(ChatKind.Group, chat.Kind);
        Assert.Equal("Нарада", chat.Title);
        Assert.Null(chat.DirectKey);
        Assert.Equal(ChatMemberRole.Owner, Role(chat, owner));
        Assert.Equal(2, chat.Members.Count);
    }

    [Fact]
    public void A_group_needs_another_person_and_keeps_to_its_size()
    {
        var owner = Guid.CreateVersion7();

        Assert.Equal("Додайте до чату хоча б одну людину.", Assert.Throws<DomainException>(() => Chat.Group(owner, null, [owner], Created)).Message);
        var tooMany = Enumerable.Range(0, Chat.MaxMembers).Select(static _ => Guid.CreateVersion7()).ToList();
        Assert.Throws<DomainException>(() => Chat.Group(owner, null, tooMany, Created));
        Assert.Equal(Chat.MaxMembers, Chat.Group(owner, null, tooMany[1..], Created).Members.Count);
    }

    [Fact]
    public void Adding_members_skips_those_already_there_and_keeps_to_the_size()
    {
        var (owner, member, newcomer) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var chat = Chat.Group(owner, null, [member], Created);
        chat.NextSequence(Created.AddMinutes(1));

        var added = chat.AddMembers([member, newcomer, newcomer], Created.AddMinutes(2));

        Assert.Equal([newcomer], added);
        var joined = chat.MemberOf(newcomer)!;
        Assert.Equal((ChatMemberRole.Member, Created.AddMinutes(2), 1L), (joined.Role, joined.JoinedAt, joined.LastReadSequence));
        var crowd = Enumerable.Range(0, Chat.MaxMembers).Select(static _ => Guid.CreateVersion7()).ToList();
        Assert.Throws<DomainException>(() => chat.AddMembers(crowd, Created.AddMinutes(3)));
        Assert.Equal(3, chat.Members.Count);
    }

    [Fact]
    public void Only_a_group_is_renamed_or_changes_its_members()
    {
        var (first, second) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var direct = Chat.Direct(first, second, Created);
        var group = Chat.Group(first, "Стара", [second], Created);

        Assert.Throws<DomainException>(() => direct.Rename("Нова"));
        Assert.Throws<DomainException>(() => direct.AddMembers([Guid.CreateVersion7()], Created));
        Assert.Throws<DomainException>(() => direct.RemoveMember(first, first));

        group.Rename("Нова");
        Assert.Equal("Нова", group.Title);
        group.Rename("  ");
        Assert.Null(group.Title);
    }

    [Fact]
    public void Messages_take_numbers_one_after_another_and_move_the_last_activity()
    {
        var chat = Chat.Group(Guid.CreateVersion7(), null, [Guid.CreateVersion7()], Created);

        Assert.Equal(1, chat.NextSequence(Created.AddMinutes(1)));
        Assert.Equal(2, chat.NextSequence(Created.AddMinutes(5)));

        Assert.Equal((2L, Created.AddMinutes(5)), (chat.LastSequence, chat.LastActivityAt));
    }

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
    public void The_last_member_leaving_leaves_nobody_to_own_the_chat()
    {
        var (owner, member) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var chat = Chat.Group(owner, null, [member], Created);

        chat.RemoveMember(member, member);
        chat.RemoveMember(owner, owner);

        Assert.Empty(chat.Members);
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
    public void Only_the_owner_removes_others_and_only_members_are_removed()
    {
        var (owner, first, later) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var chat = Chat.Group(owner, null, [first, later], Created);

        Assert.Throws<DomainException>(() => chat.RemoveMember(first, later));
        Assert.Throws<DomainException>(() => chat.RemoveMember(Guid.CreateVersion7(), later));
        Assert.Equal("Цієї людини немає в чаті.", Assert.Throws<DomainException>(() => chat.RemoveMember(owner, Guid.CreateVersion7())).Message);
        chat.RemoveMember(owner, later);

        Assert.Equal(new[] { owner, first }.Order(), chat.Members.Select(static m => m.UserId).Order());
    }

    /// <summary>
    /// The role of a person in a chat.
    /// </summary>
    /// <param name="chat">The chat.</param>
    /// <param name="userId">The person.</param>
    /// <returns>The role.</returns>
    private static ChatMemberRole Role(Chat chat, Guid userId) => chat.Members.Single(m => m.UserId == userId).Role;
}
