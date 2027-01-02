using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Commands.PostChatMessage;
using ODC.Modules.Communication.Chats.EventHandlers;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.UnitTests.Chats;

/// <summary>
/// The chat of a deal room: people write in it like in any chat, while its name and its people are the room's alone.
/// </summary>
public sealed class RoomChatTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The room the chat belongs to.
    /// </summary>
    private static readonly Guid Room = Guid.CreateVersion7();

    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="RoomChatTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases.</param>
    public RoomChatTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_chat_of_a_room_changes_its_name_and_its_people_only_through_the_room()
    {
        var chat = await OpenAsync(_world.EmployeeB.Id);
        var creator = _world.As(_world.EmployeeA).Chats;
        var member = _world.As(_world.EmployeeB).Chats;

        Result[] refusals =
        [
            await creator.RenameAsync(chat, "Інша назва", Token),
            await creator.AddMembersAsync(chat, [_world.EmployeeS.Id], Token),
            await creator.RemoveMemberAsync(chat, _world.EmployeeB.Id, Token),
            await creator.DeleteChatAsync(chat, Token),
            await member.RemoveMemberAsync(chat, _world.EmployeeB.Id, Token),
            await member.DeleteChatAsync(chat, Token),
        ];

        Assert.All(refusals, static r => Assert.False(r.IsSuccess));
        var details = (await creator.GetAsync(chat, Token)).Ok();
        Assert.Equal("Постачання паперу", details.Title);
        Assert.Equal(Room, details.DealRoomId);
        Assert.Equal(2, details.Members.Count);
    }

    [Fact]
    public async Task The_room_renames_the_chat_and_changes_its_people()
    {
        var chat = await OpenAsync(_world.EmployeeB.Id);
        await ChangeAsync(rooms => rooms.RenameAsync(chat, _world.EmployeeA.Id, "Постачання меблів", Token));
        await ChangeAsync(rooms => rooms.AddMembersAsync(chat, _world.EmployeeA.Id, [_world.EmployeeS.Id], Token));
        await ChangeAsync(rooms => rooms.RemoveMembersAsync(chat, _world.EmployeeA.Id, [_world.EmployeeB.Id], Token));

        var details = (await _world.As(_world.EmployeeS).Chats.GetAsync(chat, Token)).Ok();
        Assert.Equal("Постачання меблів", details.Title);
        Assert.Equal(new[] { _world.EmployeeA.Id, _world.EmployeeS.Id }.Order(), details.Members.Select(static m => m.User.Id).Order());
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.EmployeeB).Chats.GetAsync(chat, Token)).Failure());

        await _world.As(_world.EmployeeA).Get<IRoomChats>().AnnounceAsync(chat, [], [_world.EmployeeB.Id], Token);
        Assert.Contains(_world.ChatEvents.Removed, e => e.ChatId == chat && e.Recipients.Contains(_world.EmployeeB.Id));
    }

    [Fact]
    public async Task The_chat_of_a_closed_room_keeps_its_messages_and_takes_no_more()
    {
        var chat = await OpenAsync(_world.EmployeeB.Id);
        var member = _world.As(_world.EmployeeB).Chats;
        Assert.True((await member.SendAsync(chat, Text("Доброго дня"), Token)).IsSuccess);

        await ChangeAsync(rooms => rooms.SetClosedAsync(chat, true, Token));
        Assert.False((await member.SendAsync(chat, Text("Ще одне"), Token)).IsSuccess);
        Assert.Contains((await member.GetMessagesAsync(chat, null, null, 50, Token)).Ok().Messages, static m => m.Body.Contains("Доброго дня", StringComparison.Ordinal));

        await ChangeAsync(rooms => rooms.SetClosedAsync(chat, false, Token));
        Assert.True((await member.SendAsync(chat, Text("Ще одне"), Token)).IsSuccess);
    }

    [Fact]
    public async Task The_departure_of_a_person_leaves_the_chat_of_a_room_to_the_room()
    {
        var person = _world.AddPerson("leaves.room@example.com", (_world.AHr, _world.Employee, true));
        var chat = await OpenAsync(person.Id);
        _world.Db.StaffPositions.RemoveRange(await _world.Db.StaffPositions.Where(p => p.UserId == person.Id).ToListAsync(Token));
        await _world.Db.SaveChangesAsync(Token);

        var reaction = _world.As(_world.Admin).Get<IEnumerable<IDomainEventHandler<LeftOrganization>>>().OfType<ChatOffboarding>().Single();
        await reaction.HandleAsync(new LeftOrganization(person.Id), Token);

        Assert.True(await _world.Db.Chats.AnyAsync(c => c.Id == chat && c.Members.Any(m => m.UserId == person.Id), Token));
    }

    /// <summary>
    /// Builds a text message.
    /// </summary>
    /// <param name="body">The text.</param>
    /// <returns>The message.</returns>
    private static SendChatMessage Text(string body) => new(Guid.NewGuid(), body, []);

    /// <summary>
    /// Opens the chat of the room, created by employee A.
    /// </summary>
    /// <param name="people">The other people.</param>
    /// <returns>The chat.</returns>
    private async Task<Guid> OpenAsync(params Guid[] people)
    {
        var chat = _world.As(_world.EmployeeA).Get<IRoomChats>().Create(Room, _world.EmployeeA.Id, "Постачання паперу");
        await _world.Db.SaveChangesAsync(Token);
        await ChangeAsync(rooms => rooms.AddMembersAsync(chat, _world.EmployeeA.Id, people, Token));
        return chat;
    }

    /// <summary>
    /// Changes a chat as the room does: in a transaction the caller saves.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <returns>A task.</returns>
    private async Task ChangeAsync(Func<IRoomChats, Task> change)
    {
        await using var transaction = await _world.Db.Database.BeginTransactionAsync(Token);
        await change(_world.As(_world.EmployeeA).Get<IRoomChats>());
        await _world.Db.SaveChangesAsync(Token);
        await transaction.CommitAsync(Token);
    }
}
