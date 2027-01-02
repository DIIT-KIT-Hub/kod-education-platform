using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Commands.AddDealRoomMembers;
using ODC.Modules.Documents.Deals.Commands.CreateDealRoom;
using ODC.Modules.Documents.Deals.Commands.SetDealRoomState;
using ODC.Modules.Documents.Deals.Commands.UpdateDealRoom;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Queries.GetDealRoom;
using ODC.Modules.Documents.Deals.Queries.ListDealRooms;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomsEverywhere;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomUnits;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Deals;

/// <summary>
/// The life of a deal room: who creates, finds and changes one, its states, its revision and the number of open rooms.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DealRoomTests(PostgresDatabase database) : DealRoomTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task Whoever_creates_a_room_leads_it_and_its_chat_is_opened_with_it()
    {
        var id = await OpenRoomAsync();

        var room = await RoomAsync(Lead, id);
        Assert.Equal((DealRoomState.Open, DealRoomRole.Lead, true, false), (room.State, room.MyRole!.Value, room.CanLead, room.IsGuest));
        Assert.Equal(World.World.AHr.Name, room.UnitName);
        Assert.NotNull(room.Revision);
        Assert.NotNull(room.ChatId);
        Assert.Contains(World.Audit.Entries, e => e.Action == AuditActions.DealRoomCreated && e.EntityId == id.ToString());
    }

    [Fact]
    public async Task A_room_is_found_by_its_members_and_by_whoever_keeps_the_deals_of_its_unit()
    {
        var id = await OpenRoomAsync(World.ReaderA);

        Assert.Equal(id, Assert.Single((await Member(World.ReaderA).SendAsync(new ListDealRoomsQuery())).Items).Id);
        Assert.Equal(id, Assert.Single((await Member(Keeper).SendAsync(new ListDealRoomsQuery())).Items).Id);
        Assert.Empty((await Member(Keeper).SendAsync(new ListDealRoomsQuery { IsMine = true })).Items);
        Assert.Empty((await Member(LeadOfS).SendAsync(new ListDealRoomsQuery())).Items);
        Assert.Empty((await Member(World.RegistrarA).SendAsync(new ListDealRoomsQuery())).Items);
        Assert.Equal(ErrorType.NotFound, (await Member(LeadOfS).SendAsync(new GetDealRoomQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.RegistrarA).SendAsync(new GetDealRoomQuery(id))).Failure());

        // Keeping the deals of a unit opens the card, not the chat, and changes nothing while the room has a lead.
        var kept = await RoomAsync(Keeper, id);
        Assert.Null(kept.ChatId);
        Assert.Null(kept.MyRole);
        Assert.False(kept.CanLead);
        Assert.Null(kept.Revision);
        Assert.Equal(ErrorType.Forbidden, (await Member(Keeper).SendAsync(new UpdateDealRoomCommand(id, "Інша", null, []))).Failure());

        // A member without the permission changes nothing either.
        Assert.False((await RoomAsync(World.ReaderA, id)).CanLead);
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new UpdateDealRoomCommand(id, "Інша", null, []))).Failure());
    }

    [Fact]
    public async Task The_rooms_of_every_organization_name_the_organization()
    {
        var id = await OpenRoomAsync(World.ReaderA);

        var place = Assert.Single(await Member(World.ReaderA).SendAsync(new ListDealRoomsEverywhereQuery()));
        Assert.Equal((id, DealRoomRole.Member, 2), (place.Id, place.MyRole, place.MemberCount));
        Assert.NotEmpty(place.OrganizationCode);
        Assert.Empty(await Member(Keeper).SendAsync(new ListDealRoomsEverywhereQuery()));
    }

    [Fact]
    public async Task A_room_is_opened_only_in_a_unit_where_the_person_keeps_the_deals()
    {
        var elsewhere = new CreateDealRoomCommand("Угода", null, World.World.AHr.Id, []);
        Assert.Equal(ErrorType.Validation, (await Member(LeadOfS).SendAsync(elsewhere)).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.RegistrarA).SendAsync(elsewhere)).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(Lead).SendAsync(new CreateDealRoomCommand("Угода", null, null, [Guid.CreateVersion7()]))).Failure());
        Assert.Empty(await World.Db.DealRooms.ToListAsync(Token));
    }

    [Fact]
    public async Task The_units_offered_for_a_room_are_those_whose_deals_the_person_keeps()
    {
        // A position keeps the deals of its whole organization, the nested ones with it, as the creation of a room checks.
        var ofLead = await Member(Lead).SendAsync(new ListDealRoomUnitsQuery());
        Assert.Contains(ofLead, u => u.Id == World.World.A.Id && u.IsOrganization && u.Depth == 0);
        Assert.Contains(ofLead, u => u.Id == World.World.AHr.Id && u.Depth == 1);
        Assert.Contains(ofLead, u => u.Id == World.World.SDev.Id);

        var ofNested = await Member(LeadOfS).SendAsync(new ListDealRoomUnitsQuery());
        Assert.Contains(ofNested, u => u.Id == World.World.SDev.Id);
        Assert.DoesNotContain(ofNested, u => u.Id == World.World.A.Id || u.Id == World.World.AHr.Id);

        // Every unit offered takes a room, and no other does.
        foreach (var unit in ofNested)
        {
            Assert.NotEqual(Guid.Empty, (await Member(LeadOfS).SendAsync(new CreateDealRoomCommand("Угода", null, unit.Id, []))).Ok());
        }

        Assert.Equal(ErrorType.Validation, (await Member(LeadOfS).SendAsync(new CreateDealRoomCommand("Угода", null, World.World.AHr.Id, []))).Failure());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Member(World.ReaderA).SendAsync(new ListDealRoomUnitsQuery()));
    }

    [Fact]
    public async Task A_change_names_the_revision_it_was_made_from()
    {
        var id = await OpenRoomAsync();
        var shown = (await RoomAsync(Lead, id)).Revision;
        Done(await Member(Lead).SendAsync(new UpdateDealRoomCommand(id, "Постачання меблів", null, [], shown)));

        Refused("concurrency", await Member(Lead).SendAsync(new UpdateDealRoomCommand(id, "Постачання паперу", null, [], shown)));
        Refused("concurrency", await Member(Lead).SendAsync(new SetDealRoomStateCommand(id, DealRoomState.Closed, shown)));
        var room = await RoomAsync(Lead, id);
        Assert.Equal(("Постачання меблів", DealRoomState.Open), (room.Name, room.State));
    }

    [Fact]
    public async Task A_closed_room_is_read_and_takes_nothing_new_until_it_is_opened_again()
    {
        var id = await OpenRoomAsync(World.ReaderA);
        await MoveAsync(id, DealRoomState.Closed);

        Assert.NotNull((await RoomAsync(World.ReaderA, id)).ClosedAt);
        Refused("deal_room_closed", await Member(Lead).SendAsync(new UpdateDealRoomCommand(id, "Інша", null, [])));
        Refused("deal_room_closed", await Member(Lead).SendAsync(new AddDealRoomMembersCommand(id, [World.SignerA.Id], DealRoomRole.Member)));

        await MoveAsync(id, DealRoomState.Archived);
        Assert.Equal(ErrorType.Validation, (await Member(Lead).SendAsync(new SetDealRoomStateCommand(id, DealRoomState.Closed))).Failure());
        Assert.Equal(DealRoomState.Archived, (await RoomAsync(World.ReaderA, id)).State);

        await MoveAsync(id, DealRoomState.Open);
        Assert.Null((await RoomAsync(Lead, id)).ClosedAt);
        Done(await Member(Lead).SendAsync(new AddDealRoomMembersCommand(id, [World.SignerA.Id], DealRoomRole.Member)));
        Assert.Equal(
            [DealRoomEventKind.Created, DealRoomEventKind.MemberAdded, DealRoomEventKind.Closed, DealRoomEventKind.Archived, DealRoomEventKind.Reopened, DealRoomEventKind.MemberAdded],
            await World.Db.DealRoomEvents.AsNoTracking().Where(e => e.RoomId == id).OrderBy(static e => e.Id).Select(static e => e.Kind).ToListAsync(Token));
    }

    [Fact]
    public async Task A_guest_reads_a_closed_room_and_not_one_in_the_archive()
    {
        var partner = await PartnerAsync();
        var id = await OpenRoomAsync(partner);
        Assert.True((await Guest(partner).SendAsync(new GetDealRoomQuery(id))).Ok().IsGuest);

        await MoveAsync(id, DealRoomState.Closed);
        Assert.NotNull((await Guest(partner).SendAsync(new GetDealRoomQuery(id))).Ok().ChatId);

        await MoveAsync(id, DealRoomState.Archived);
        Assert.Equal(ErrorType.NotFound, (await Guest(partner).SendAsync(new GetDealRoomQuery(id))).Failure());
        Assert.Empty((await Guest(partner).SendAsync(new ListDealRoomsQuery())).Items);

        await MoveAsync(id, DealRoomState.Open);
        Assert.Single((await Guest(partner).SendAsync(new ListDealRoomsQuery())).Items);
    }

    [Fact]
    public async Task An_organization_has_a_limited_number_of_open_rooms()
    {
        var closed = await OpenRoomAsync();
        await MoveAsync(closed, DealRoomState.Closed);
        await FillAsync(Enumerable.Range(1, DealRoom.MaxOpen - 1).Select(i => new DealRoom($"Угода {i}", null, World.World.AHr.Id, Lead.Id)));

        var results = await SendAtOnceAsync(Lead, static i => new CreateDealRoomCommand($"Ще одна {i}", null, null, []));
        AssertOneFits(results, "deal_room_limit");
        Refused("deal_room_limit", await Member(Lead).SendAsync(new SetDealRoomStateCommand(closed, DealRoomState.Open)));
    }
}
