using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyOptions;
using ODC.Modules.Documents.Deals.Commands.AddDealRoomMembers;
using ODC.Modules.Documents.Deals.Commands.CreateDealRoom;
using ODC.Modules.Documents.Deals.Commands.RemoveDealRoomMember;
using ODC.Modules.Documents.Deals.Commands.SetDealRoomMemberRole;
using ODC.Modules.Documents.Deals.Commands.UpdateDealRoom;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.EventHandlers;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Queries.GetDealRoom;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomMemberCandidates;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomMembers;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Deals;

/// <summary>
/// The people of a deal room: who lets whom in and takes whom out, the last lead, the guests and those who left the
/// organization; the chat of the room has the same people.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DealRoomMemberTests(PostgresDatabase database) : DealRoomTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_lead_lets_people_in_and_a_member_or_a_guest_nobody()
    {
        var partner = await PartnerAsync();
        var id = await OpenRoomAsync(World.ReaderA, partner);

        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new AddDealRoomMembersCommand(id, [World.SignerA.Id], DealRoomRole.Member))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Guest(partner).SendAsync(new AddDealRoomMembersCommand(id, [World.SignerA.Id], DealRoomRole.Member))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Guest(partner).SendAsync(new RemoveDealRoomMemberCommand(id, World.ReaderA.Id))).Failure());
        Refused("deal_room_member_taken", await Member(Lead).SendAsync(new AddDealRoomMembersCommand(id, [World.SignerA.Id, World.ReaderA.Id], DealRoomRole.Member)));

        // Nobody who cannot open documents is let in.
        Assert.Equal(ErrorType.Validation, (await Member(Lead).SendAsync(new AddDealRoomMembersCommand(id, [World.OutsiderA.Id], DealRoomRole.Member))).Failure());

        var people = (await Guest(partner).SendAsync(new ListDealRoomMembersQuery(id))).Ok();
        Assert.Equal(new[] { Lead.Id, World.ReaderA.Id, partner.Id }.Order(), people.Select(static p => p.User.Id).Order());
        Assert.Equal(Lead.Id, people[0].User.Id);
        Assert.True(Assert.Single(people, p => p.User.Id == partner.Id).IsGuest);
        await AssertChatFollowsAsync(id);
    }

    [Fact]
    public async Task A_lead_finds_whom_to_let_in_without_the_right_to_write_documents()
    {
        var keepers = new Role("deal-keeper", "deal-keeper", null, isSystem: false);
        keepers.SetPermissions([Permissions.Documents.View, Permissions.Chats.Use, Permissions.Deals.Manage]);
        World.World.Master.Roles.Add(keepers);
        await World.World.Master.SaveChangesAsync(Token);
        var keeper = World.Person("deal.only@example.com", "Павленко", "Поліна", World.World.AHr, keepers);
        var partner = await PartnerAsync();
        var id = (await Member(keeper).SendAsync(new CreateDealRoomCommand("Оренда складу", null, null, []))).Ok();

        async Task<List<Guid>> FindAsync(string term, DealRoomRole role = DealRoomRole.Member)
            => [.. (await Member(keeper).SendAsync(new ListDealRoomMemberCandidatesQuery(id, term, role))).Ok().Select(static p => p.Id)];

        // People of the organization by a part of the name, in any order of the words; a lead only among who keeps deals.
        Assert.Equal([World.ReaderA.Id], await FindAsync("Ірина Іван"));
        Assert.Empty(await FindAsync("Іваненко", DealRoomRole.Lead));
        Assert.Equal([Lead.Id], await FindAsync("Лисенко", DealRoomRole.Lead));

        // Nobody who cannot open documents, nobody by one letter, and nobody who is in the room already.
        Assert.Empty(await FindAsync("Коваль"));
        Assert.Empty(await FindAsync("І"));
        Assert.Empty(await FindAsync("Павленко"));
        Done(await Member(keeper).SendAsync(new AddDealRoomMembersCommand(id, [World.ReaderA.Id], DealRoomRole.Member)));
        Assert.Empty(await FindAsync("Іваненко"));

        // A person of another organization only by the whole address, and never to lead.
        Assert.Empty(await FindAsync("partner@"));
        Assert.Equal([partner.Id], await FindAsync("partner@example.com"));
        Assert.Empty(await FindAsync("partner@example.com", DealRoomRole.Lead));
        Done(await Member(keeper).SendAsync(new AddDealRoomMembersCommand(id, [partner.Id], DealRoomRole.Member)));
        Assert.Empty(await FindAsync("partner@example.com"));

        // Only who leads the room asks; the counterparties of a deal are picked without the right to write documents too.
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new ListDealRoomMemberCandidatesQuery(id, "Бондар"))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Guest(partner).SendAsync(new ListDealRoomMemberCandidatesQuery(id, "Бондар"))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(LeadOfS).SendAsync(new ListDealRoomMemberCandidatesQuery(id, "Бондар"))).Failure());
        Assert.Empty(await Member(keeper).SendAsync(new ListCounterpartyOptionsQuery("немає такого")));
    }

    [Fact]
    public async Task A_room_always_keeps_a_lead()
    {
        var id = await OpenRoomAsync(World.ReaderA, SecondLead);

        Refused("deal_room_last_lead", await Member(Lead).SendAsync(new RemoveDealRoomMemberCommand(id, Lead.Id)));
        Refused("deal_room_last_lead", await Member(Lead).SendAsync(new SetDealRoomMemberRoleCommand(id, Lead.Id, DealRoomRole.Member)));
        Assert.Equal(ErrorType.Validation, (await Member(Lead).SendAsync(new SetDealRoomMemberRoleCommand(id, World.ReaderA.Id, DealRoomRole.Lead))).Failure());

        Done(await Member(Lead).SendAsync(new SetDealRoomMemberRoleCommand(id, SecondLead.Id, DealRoomRole.Lead)));
        Done(await Member(Lead).SendAsync(new RemoveDealRoomMemberCommand(id, Lead.Id)));

        // Who left still keeps the deals of the unit, but another person leads the room now.
        Assert.False((await RoomAsync(Lead, id)).CanLead);
        Assert.True((await RoomAsync(SecondLead, id)).CanLead);
        await AssertChatFollowsAsync(id);
    }

    [Fact]
    public async Task A_guest_never_leads_a_room()
    {
        var partner = await PartnerAsync();
        var id = await OpenRoomAsync();

        Assert.Equal(ErrorType.Validation, (await Member(Lead).SendAsync(new AddDealRoomMembersCommand(id, [partner.Id], DealRoomRole.Lead))).Failure());
        await JoinAsync(id, partner);
        Assert.Equal(ErrorType.Validation, (await Member(Lead).SendAsync(new SetDealRoomMemberRoleCommand(id, partner.Id, DealRoomRole.Lead))).Failure());
    }

    [Fact]
    public async Task Whoever_leaves_or_is_taken_out_opens_the_room_no_more_and_begins_anew_when_let_in_again()
    {
        var partner = await PartnerAsync();
        var id = await OpenRoomAsync(World.ReaderA, partner);
        Done(await Member(World.ReaderA).SendAsync(new RemoveDealRoomMemberCommand(id, World.ReaderA.Id)));
        Done(await Member(Lead).SendAsync(new RemoveDealRoomMemberCommand(id, partner.Id)));

        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new GetDealRoomQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Guest(partner).SendAsync(new GetDealRoomQuery(id))).Failure());
        await AssertChatFollowsAsync(id);

        Pass(TimeSpan.FromDays(1));
        await JoinAsync(id, partner);
        Assert.Equal(World.Clock.Now, (await Guest(partner).SendAsync(new GetDealRoomQuery(id))).Ok().JoinedAt);
        Assert.Equal(1, await World.Db.DealRoomMembers.CountAsync(m => m.RoomId == id && m.UserId == partner.Id, Token));
    }

    [Fact]
    public async Task The_guests_of_a_room_are_let_into_the_organization_while_they_are_in_it()
    {
        var partner = await PartnerAsync();
        var id = await OpenRoomAsync(partner);
        var evidence = new DealRoomParticipation(World.Db);

        Assert.Equal(new Dictionary<Guid, bool> { [partner.Id] = true }, await evidence.FindAsync([partner.Id, World.SignerA.Id], Token));
        Done(await Member(Lead).SendAsync(new RemoveDealRoomMemberCommand(id, partner.Id)));
        Assert.Equal(new Dictionary<Guid, bool> { [partner.Id] = false }, await evidence.FindAsync([partner.Id], Token));
    }

    [Fact]
    public async Task A_departure_from_the_organization_ends_the_places_taken_up_to_it()
    {
        var before = await OpenRoomAsync(World.ReaderA);
        Pass(TimeSpan.FromMinutes(1));
        await World.Db.Members.Where(m => m.Id == World.ReaderA.Id).ExecuteUpdateAsync(s => s.SetProperty(static m => m.LeftAt, World.Clock.Now), Token);

        // Hired again before the event was delivered: nothing goes.
        await DepartAsync(World.ReaderA);
        Assert.True(await IsInAsync(before, World.ReaderA));

        await World.Db.StaffPositions.Where(p => p.UserId == World.ReaderA.Id).ExecuteDeleteAsync(Token);
        Pass(TimeSpan.FromMinutes(1));
        World.PermissionsElsewhere[World.ReaderA.Id] = new HashSet<string>([Permissions.Documents.View]);
        World.World.WorksElsewhere(World.ReaderA, World.World.B.Id);
        var after = await OpenRoomAsync(World.ReaderA);

        // Until the event is delivered, the former member opens as a guest only the room they were let into since.
        Assert.Equal(ErrorType.NotFound, (await Guest(World.ReaderA).SendAsync(new GetDealRoomQuery(before))).Failure());
        Assert.True((await Guest(World.ReaderA).SendAsync(new GetDealRoomQuery(after))).IsSuccess);

        await DepartAsync(World.ReaderA);
        await DepartAsync(World.ReaderA);
        Assert.False(await IsInAsync(before, World.ReaderA));
        Assert.True(await IsInAsync(after, World.ReaderA));
        await AssertChatFollowsAsync(before);
        await AssertChatFollowsAsync(after);
    }

    [Fact]
    public async Task Whoever_keeps_the_deals_of_the_unit_takes_over_a_room_nobody_leads()
    {
        var id = await OpenRoomAsync(World.ReaderA);
        await World.Db.DealRoomMembers.Where(m => m.RoomId == id && m.UserId == Lead.Id).ExecuteUpdateAsync(s => s.SetProperty(static m => m.LeftAt, World.Clock.Now), Token);

        Assert.True((await RoomAsync(Keeper, id)).CanLead);
        Done(await Member(Keeper).SendAsync(new AddDealRoomMembersCommand(id, [SecondLead.Id], DealRoomRole.Lead)));
        Assert.False((await RoomAsync(Keeper, id)).CanLead);
        Done(await Member(SecondLead).SendAsync(new UpdateDealRoomCommand(id, "Далі веде інша людина", null, [])));
    }

    [Fact]
    public async Task A_room_has_a_limited_number_of_people()
    {
        var id = await OpenRoomAsync();
        var people = Enumerable.Range(1, DealRoom.MaxMembers)
            .Select(i => World.Person($"deal.member.{i}@example.com", "Учасник", $"Номер{(char)('а' + (i % 26))}", World.World.AHr, World.Reader, save: false))
            .ToList();
        await World.Db.SaveChangesAsync(Token);
        await World.World.Master.SaveChangesAsync(Token);

        Refused("deal_room_member_limit", await Member(Lead).SendAsync(new AddDealRoomMembersCommand(id, [.. people.Select(static p => p.Id)], DealRoomRole.Member)));
        await JoinAsync(id, [.. people.Skip(1)]);
        Refused("deal_room_member_limit", await Member(Lead).SendAsync(new AddDealRoomMembersCommand(id, [people[0].Id], DealRoomRole.Member)));
    }

    /// <summary>
    /// Delivers the departure of a person.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>A task.</returns>
    private Task DepartAsync(User user)
    {
        var session = Member(Lead);
        var reaction = new DealRoomOffboarding(Dated, session.Get<DealRoomDesk>(), session.Get<IRoomChats>(), session.Get<IAuditLogger>(), World.Clock);
        return reaction.HandleAsync(new LeftOrganization(user.Id), Token);
    }

    /// <summary>
    /// Whether a person is in a room.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="user">The person.</param>
    /// <returns>Whether they are.</returns>
    private Task<bool> IsInAsync(Guid room, User user) => World.Db.DealRoomMembers.AnyAsync(m => m.RoomId == room && m.UserId == user.Id && m.LeftAt == null, Token);

    /// <summary>
    /// Holds the chat of a room to its people.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <returns>A task.</returns>
    private async Task AssertChatFollowsAsync(Guid room)
    {
        var people = await World.Db.DealRoomMembers.Where(m => m.RoomId == room && m.LeftAt == null).Select(static m => m.UserId).ToListAsync(Token);
        var chat = await World.Db.Chats.AsNoTracking().Include(static c => c.Members).SingleAsync(c => c.DealRoomId == room, Token);
        Assert.Equal(people.Order(), chat.Members.Select(static m => m.UserId).Order());
    }
}
