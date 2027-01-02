using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Commands.AddDealRoomDocument;
using ODC.Modules.Documents.Deals.Commands.DeclineDealRoomOffer;
using ODC.Modules.Documents.Deals.Commands.OfferDealRoomFile;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Queries.GetDealRoom;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.UnitTests.Deals;

/// <summary>
/// Who is told of what happens in a deal room, and what stays of an erased person there.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DealRoomNotificationTests(PostgresDatabase database) : DealRoomTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task Whoever_is_let_in_learns_of_it_and_opening_the_room_settles_it()
    {
        var room = await OpenRoomAsync(World.ReaderA);

        var told = Assert.Single(await UnreadAsync(room));
        Assert.Equal((World.ReaderA.Id, NotificationKind.DealJoined, "Постачання паперу"), (told.UserId, told.Kind, told.Subject));
        Assert.Equal($"/deals/{room}", told.Link);

        Assert.True((await Member(World.ReaderA).SendAsync(new GetDealRoomQuery(room))).IsSuccess);
        Assert.Empty(await UnreadAsync(room));
    }

    [Fact]
    public async Task The_documents_a_room_shows_are_told_of_together_and_never_by_their_titles()
    {
        var room = await OpenRoomAsync(World.ReaderA);
        await PutAsync(room, submit: false, "Прихована чернетка");
        Assert.DoesNotContain(await UnreadAsync(room), static n => n.Kind == NotificationKind.DealDocumentAdded);

        await PutAsync(room, submit: true, "Таємний договір");
        await PutAsync(room, submit: true, "Таємний додаток");

        var told = Assert.Single(await UnreadAsync(room), static n => n.Kind == NotificationKind.DealDocumentAdded);
        Assert.Equal((World.ReaderA.Id, 2, "Постачання паперу"), (told.UserId, told.Count, told.Subject));
        Assert.Null(told.Preview);
    }

    [Fact]
    public async Task An_offered_file_waits_for_the_leads_until_nothing_waits_and_its_submitter_learns_the_decision()
    {
        var room = await OpenRoomAsync(World.ReaderA);
        var first = await OfferAsync(room);
        var second = await OfferAsync(room);
        var asked = Assert.Single(await UnreadAsync(room), static n => n.Kind == NotificationKind.DealOfferMade);
        Assert.Equal((Lead.Id, 2), (asked.UserId, asked.Count));
        Assert.Null(asked.Preview);

        Done(await Member(Lead).SendAsync(new DeclineDealRoomOfferCommand(room, first, "Немає підпису")));
        Assert.Contains(await UnreadAsync(room), static n => n.Kind == NotificationKind.DealOfferMade);
        Done(await Member(Lead).SendAsync(new DeclineDealRoomOfferCommand(room, second, "Немає підпису")));

        var left = await UnreadAsync(room);
        Assert.DoesNotContain(left, static n => n.Kind == NotificationKind.DealOfferMade);
        var declined = left.Where(static n => n.Kind == NotificationKind.DealOfferDeclined).ToList();
        Assert.Equal(2, declined.Count);
        Assert.All(declined, n => Assert.Equal(World.ReaderA.Id, n.UserId));
    }

    [Fact]
    public async Task The_names_of_the_files_and_the_reasons_go_with_an_erased_person_and_the_history_stays()
    {
        var room = await OpenRoomAsync(World.ReaderA, World.SignerA);
        var erased = await OfferAsync(room);
        var kept = (await Member(World.SignerA).SendAsync(new OfferDealRoomFileCommand(room, Upload("act.pdf")))).Ok();
        Done(await Member(Lead).SendAsync(new DeclineDealRoomOfferCommand(room, erased, "Іваненко помилився")));

        await using (var db = World.OpenContext())
        {
            await new DealRoomTraces().ForgetAsync(db, [World.ReaderA.Id], Token);
            await db.SaveChangesAsync(Token);
        }

        await using var read = World.OpenContext();
        var offers = await read.DealRoomOffers.AsNoTracking().ToDictionaryAsync(static o => o.Id, Token);
        Assert.Equal(("file.pdf", DealOfferState.Declined), (offers[erased].FileName, offers[erased].State));
        Assert.Null(offers[erased].Reason);
        Assert.Equal("act.pdf", offers[kept].FileName);
        var subjects = await read.DealRoomEvents.AsNoTracking().Where(static e => e.Subject != null).Select(static e => e.Subject).ToListAsync(Token);
        Assert.Equal(["act.pdf"], subjects);
    }

    /// <summary>
    /// Writes a document of the lead and puts it into a room.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="submit">Whether to send the document for signing first.</param>
    /// <param name="title">Its title.</param>
    /// <returns>A task.</returns>
    private async Task PutAsync(Guid room, bool submit, string title)
    {
        var id = (await Member(Lead).SendAsync(Create([World.SignerA], submit, title: title))).Ok();
        Done(await Member(Lead).SendAsync(new AddDealRoomDocumentCommand(room, id)));
    }

    /// <summary>
    /// Offers a file as reader A.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <returns>The offer.</returns>
    private async Task<Guid> OfferAsync(Guid room)
        => (await Member(World.ReaderA).SendAsync(new OfferDealRoomFileCommand(room, Upload("ivanenko.pdf")))).Ok();

    /// <summary>
    /// The unread notifications about a room.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <returns>The notifications.</returns>
    private async Task<List<Notification>> UnreadAsync(Guid room)
    {
        await using var db = World.OpenContext();
        return await db.Set<Notification>().AsNoTracking().Where(n => n.EntityId == room && n.ReadAt == null).ToListAsync(Token);
    }
}
