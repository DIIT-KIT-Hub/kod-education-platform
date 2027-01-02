using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Commands.AddDealRoomMembers;
using ODC.Modules.Documents.Deals.Commands.CreateDealRoom;
using ODC.Modules.Documents.Deals.Commands.SetDealRoomState;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Queries.GetDealRoom;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The common steps of the tests of the deal rooms: who leads them, who keeps those of a unit, and a partner from another
/// organization.
/// </summary>
public abstract class DealRoomTestBase : DocumentCardTestBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DealRoomTestBase"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    private protected DealRoomTestBase(PostgresDatabase database)
        : base(database)
    {
        var leads = new Role("deal-lead", "deal-lead", null, isSystem: false);
        leads.SetPermissions([Permissions.Documents.View, Permissions.Documents.Create, Permissions.Documents.Sign, Permissions.Chats.Use, Permissions.Deals.Manage]);
        World.World.Master.Roles.Add(leads);
        World.World.Master.SaveChanges();
        Lead = World.Person("deal.lead@example.com", "Лисенко", "Любов", World.World.AHr, leads);
        SecondLead = World.Person("deal.lead.2@example.com", "Мартиненко", "Максим", World.World.AHr, leads);
        Keeper = World.Person("deal.keeper@example.com", "Науменко", "Ніна", World.World.A, leads);
        LeadOfS = World.Person("deal.lead.s@example.com", "Остапенко", "Остап", World.World.SDev, leads);
    }

    /// <summary>
    /// Gets who leads the rooms: an author of the HR division of A.
    /// </summary>
    private protected User Lead { get; }

    /// <summary>
    /// Gets another person of the HR division who may lead rooms.
    /// </summary>
    private protected User SecondLead { get; }

    /// <summary>
    /// Gets who keeps the deals of the whole organization A without being in its rooms.
    /// </summary>
    private protected User Keeper { get; }

    /// <summary>
    /// Gets who keeps the deals of the subsidiary S alone.
    /// </summary>
    private protected User LeadOfS { get; }

    /// <summary>
    /// Fails unless a change was made.
    /// </summary>
    /// <param name="result">The answer.</param>
    private protected static void Done(Result result) => Assert.True(result.IsSuccess, result.Error?.Message);

    /// <summary>
    /// Fails unless a change was refused with a code.
    /// </summary>
    /// <param name="code">The error code.</param>
    /// <param name="result">The answer.</param>
    private protected static void Refused(string code, Result result)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.Error.Code);
    }

    /// <summary>
    /// Creates a room led by <see cref="Lead"/>.
    /// </summary>
    /// <param name="members">Its other people.</param>
    /// <returns>The room.</returns>
    private protected async Task<Guid> OpenRoomAsync(params User[] members)
    {
        var room = (await Member(Lead).SendAsync(new CreateDealRoomCommand("Постачання паперу", "Договір на 2027 рік", null, []))).Ok();
        if (members.Length > 0)
        {
            await JoinAsync(room, members);
        }

        return room;
    }

    /// <summary>
    /// Lets people into a room.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="members">The people.</param>
    /// <returns>A task.</returns>
    private protected async Task JoinAsync(Guid room, params User[] members)
        => Done(await Member(Lead).SendAsync(new AddDealRoomMembersCommand(room, [.. members.Select(static m => m.Id)], DealRoomRole.Member)));

    /// <summary>
    /// Moves a room to another state as its lead.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="state">The state.</param>
    /// <returns>A task.</returns>
    private protected async Task MoveAsync(Guid room, DealRoomState state)
        => Done(await Member(Lead).SendAsync(new SetDealRoomStateCommand(room, state, (await RoomAsync(Lead, room)).Revision)));

    /// <summary>
    /// Opens a room as a person of the organization.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="room">The room.</param>
    /// <returns>The room.</returns>
    private protected async Task<DealRoomDto> RoomAsync(User user, Guid room) => (await Member(user).SendAsync(new GetDealRoomQuery(room))).Ok();

    /// <summary>
    /// Adds a person who works only in organization B and may read documents and write in chats there. The tests keep both
    /// organizations in one database, so the copy the account got there is taken away.
    /// </summary>
    /// <param name="mailbox">The mailbox.</param>
    /// <returns>The person.</returns>
    private protected async Task<User> PartnerAsync(string mailbox = "partner")
    {
        var partner = new User($"{mailbox}@example.com", "Партнер", "Павло", null) { NormalizedEmail = $"{mailbox}@example.com".ToUpperInvariant() };
        World.World.Master.Users.Add(partner);
        await World.World.Master.SaveChangesAsync(Token);
        World.Db.ChangeTracker.Clear();
        await World.Db.Members.Where(m => m.Id == partner.Id).ExecuteDeleteAsync(Token);
        World.World.WorksElsewhere(partner, World.World.B.Id);
        World.PermissionsElsewhere[partner.Id] = new HashSet<string>([Permissions.Documents.View, Permissions.Documents.Sign, Permissions.Chats.Use]);
        return partner;
    }
}
