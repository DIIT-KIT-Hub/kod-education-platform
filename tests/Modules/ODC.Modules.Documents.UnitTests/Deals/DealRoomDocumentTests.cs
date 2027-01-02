using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Commands.AddDealRoomDocument;
using ODC.Modules.Documents.Deals.Commands.RemoveDealRoomDocument;
using ODC.Modules.Documents.Deals.Commands.RemoveDealRoomMember;
using ODC.Modules.Documents.Deals.Commands.UpdateDealRoomDocument;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomDocumentCandidates;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomDocuments;
using ODC.Modules.Documents.Deals.Queries.ListRoomsOfDocument;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Comments.Commands.AddDocumentComment;
using ODC.Modules.Documents.Documents.Comments.Queries.ListDocumentComments;
using ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Deals;

/// <summary>
/// The documents of a deal room: who puts them there, and what the room opens to whom — before a person joined, after they
/// left, a draft, a document being corrected, its annexes, a closed room and an archived one.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DealRoomDocumentTests(PostgresDatabase database) : DealRoomTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_room_opens_a_sent_document_to_its_members_alone()
    {
        var partner = await PartnerAsync();
        var room = await OpenRoomAsync(World.ReaderA, partner);
        var id = await WriteAsync(submit: true);
        Assert.False(await OpensAsync(Member(World.ReaderA), id));
        Assert.False(await OpensAsync(Guest(partner), id));

        await PutAsync(room, id);

        Assert.True(await OpensAsync(Member(World.ReaderA), id));
        Assert.True(await OpensAsync(Guest(partner), id));
        Assert.False(await OpensAsync(Member(SecondLead), id));
        var seen = Assert.Single((await Guest(partner).SendAsync(new ListDealRoomDocumentsQuery(room))).Ok().Items);
        Assert.Equal((id, 1, false, false), (seen.DocumentId, seen.Position, seen.CanShowDraft, seen.CanRemove));
        Assert.Equal(room, Assert.Single((await Guest(partner).SendAsync(new ListRoomsOfDocumentQuery(id))).Ok()).RoomId);
    }

    [Fact]
    public async Task The_room_gives_reading_and_nothing_else()
    {
        var partner = await PartnerAsync();
        var room = await OpenRoomAsync(partner);
        var id = await WriteAsync(submit: true);
        await PutAsync(room, id);

        var actions = (await Guest(partner).SendAsync(new GetDocumentQuery(id))).Ok().Actions;
        Assert.False(actions.CanSign || actions.CanReject || actions.CanApprove || actions.CanAcknowledge || actions.CanArchive || actions.CanAnnul || actions.CanWithdraw);
        Assert.Equal(ErrorType.Forbidden, (await Guest(partner).SendAsync(new AddDocumentCommentCommand(id, "Питання"))).Failure());
        Assert.False((await Guest(partner).SendAsync(new ListDocumentCommentsQuery(id))).Ok().CanWrite);
    }

    [Fact]
    public async Task What_happened_before_a_person_and_the_document_met_in_the_room_is_not_theirs()
    {
        var partner = await PartnerAsync();
        var room = await OpenRoomAsync(World.ReaderA);
        var id = await WriteAsync(submit: true);
        Pass(TimeSpan.FromHours(1));
        await PutAsync(room, id);
        var added = World.Clock.Now;
        Pass(TimeSpan.FromHours(1));
        await JoinAsync(room, partner);

        Assert.Equal(added, (await Member(World.ReaderA).Get<DocumentAccess>().FindAsync(id, Token))!.Since);
        var reading = await Guest(partner).Get<DocumentAccess>().FindAsync(id, Token);
        Assert.Equal((World.Clock.Now, false, true), (reading!.Since!.Value, reading.IsOnRoute, reading.IsOnlyInRoom));
        Assert.Equal(reading.Since, reading.FormerSince);
    }

    [Fact]
    public async Task Whoever_left_or_was_taken_out_sees_the_documents_no_more_until_let_in_again()
    {
        var partner = await PartnerAsync();
        var room = await OpenRoomAsync(World.ReaderA, partner);
        var id = await WriteAsync(submit: true);
        await PutAsync(room, id);

        Done(await Member(World.ReaderA).SendAsync(new RemoveDealRoomMemberCommand(room, World.ReaderA.Id)));
        Done(await Member(Lead).SendAsync(new RemoveDealRoomMemberCommand(room, partner.Id)));
        Assert.False(await OpensAsync(Member(World.ReaderA), id));
        Assert.False(await OpensAsync(Guest(partner), id));

        Pass(TimeSpan.FromDays(1));
        await JoinAsync(room, partner);
        Assert.True(await OpensAsync(Guest(partner), id));
        Assert.Equal(World.Clock.Now, (await Guest(partner).Get<DocumentAccess>().FindAsync(id, Token))!.Since);
    }

    [Fact]
    public async Task A_former_member_let_into_a_room_as_a_guest_reads_nothing_of_the_time_they_worked_here()
    {
        var id = await WriteAsync(submit: true);
        Pass(TimeSpan.FromDays(1));
        await World.Db.Members.Where(m => m.Id == World.SignerA.Id).ExecuteUpdateAsync(s => s.SetProperty(static m => m.LeftAt, World.Clock.Now), Token);
        Pass(TimeSpan.FromDays(1));
        await PutDirectlyAsync(await OpenRoomAsync(), id, World.SignerA);

        var reading = await Guest(World.SignerA).Get<DocumentAccess>().FindAsync(id, Token);
        Assert.Equal((World.Clock.Now, false), (reading!.Since!.Value, reading.IsOnRoute));
    }

    [Fact]
    public async Task A_document_taken_out_is_closed_at_once_and_its_people_lose_what_their_notifications_quote()
    {
        var partner = await PartnerAsync();
        var room = await OpenRoomAsync(World.ReaderA, World.SignerA, partner);
        var id = await WriteAsync(submit: true);
        await PutAsync(room, id);

        // The signer stays on the route, and the author is the author.
        var session = Member(Lead);
        await session.Get<DealRoomPapers>().WithholdAsync(room, id, Token);
        var withheld = Assert.Single(session.Get<DomainEvents>().TakeIntegrationEvents().OfType<ItemWithheld>());
        Assert.Equal(id, withheld.ItemId);
        Assert.Equal(new[] { World.ReaderA.Id, partner.Id }.Order(), withheld.UserIds.Order());

        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new RemoveDealRoomDocumentCommand(room, id))).Failure());
        Done(await Member(Lead).SendAsync(new RemoveDealRoomDocumentCommand(room, id)));
        Assert.False(await OpensAsync(Member(World.ReaderA), id));
        Assert.False(await OpensAsync(Guest(partner), id));
        Assert.True(await OpensAsync(Member(World.SignerA), id));
        Assert.Equal(
            new[] { DealRoomEventKind.DocumentAdded, DealRoomEventKind.DocumentRemoved },
            await World.Db.DealRoomEvents.Where(e => e.RoomId == room && e.DocumentId == id).OrderBy(static e => e.Moment).ThenBy(static e => e.Kind).Select(static e => e.Kind).ToListAsync(Token));
    }

    [Fact]
    public async Task A_draft_is_shown_only_where_the_room_says_so()
    {
        var partner = await PartnerAsync();
        var room = await OpenRoomAsync(World.ReaderA, partner);
        var id = await WriteAsync(submit: false);
        await PutAsync(room, id);

        Assert.False(await OpensAsync(Member(World.ReaderA), id));
        Assert.False(await OpensAsync(Guest(partner), id));
        var told = (await Guest(partner).SendAsync(new ListDealRoomDocumentsQuery(room))).Ok();
        Assert.Empty(told.Items);
        Assert.Equal(0, told.HiddenCount);

        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new UpdateDealRoomDocumentCommand(room, id, true, null))).Failure());
        Done(await Member(Lead).SendAsync(new UpdateDealRoomDocumentCommand(room, id, true, null)));
        Assert.True(await OpensAsync(Member(World.ReaderA), id));
        Assert.True(await OpensAsync(Guest(partner), id));

        Done(await Member(Lead).SendAsync(new UpdateDealRoomDocumentCommand(room, id, false, null)));
        Assert.False(await OpensAsync(Guest(partner), id));
        Done(await Member(Lead).SendAsync(await SendingAsync(id)));
        Assert.True(await OpensAsync(Guest(partner), id));
    }

    [Fact]
    public async Task While_the_author_corrects_a_document_the_room_shows_what_was_sent()
    {
        var partner = await PartnerAsync();
        var room = await OpenRoomAsync(World.ReaderA, partner);
        var id = await WriteAsync(submit: true, "Надісланий договір");
        await PutAsync(room, id);
        await RefuseAsync(id, World.SignerA);
        var saved = await Member(Lead).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Виправлений договір", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id), Cades, false, null, AnnexRevisions: []));
        Assert.True(saved.IsSuccess, saved.Error?.Message);

        Assert.Equal("Надісланий договір", (await Guest(partner).SendAsync(new GetDocumentQuery(id))).Ok().Title);
        Assert.Equal("Надісланий договір", Assert.Single((await Member(World.ReaderA).SendAsync(new ListDealRoomDocumentsQuery(room))).Ok().Items).Title);
        Assert.Equal("Виправлений договір", Assert.Single((await Member(Lead).SendAsync(new ListDealRoomDocumentsQuery(room))).Ok().Items).Title);

        Done(await Member(Lead).SendAsync(await SendingAsync(id)));
        Assert.Equal("Виправлений договір", (await Guest(partner).SendAsync(new GetDocumentQuery(id))).Ok().Title);
    }

    [Fact]
    public async Task The_annexes_follow_their_main_document()
    {
        var partner = await PartnerAsync();
        var room = await OpenRoomAsync(partner);
        var id = await WriteAsync(submit: false);
        var annex = (await Member(Lead).SendAsync(new AddAnnexCommand(id, Upload("annex.pdf", "%PDF-1.4 annex")))).Ok();

        Refused("deal_room_document_unavailable", await Member(Lead).SendAsync(new AddDealRoomDocumentCommand(room, annex)));
        await PutAsync(room, id);
        Assert.False(await OpensAsync(Guest(partner), annex));
        Done(await Member(Lead).SendAsync(await SendingAsync(id)));
        Assert.True(await OpensAsync(Guest(partner), annex));
        Assert.Equal(room, Assert.Single((await Member(Lead).SendAsync(new ListRoomsOfDocumentQuery(annex))).Ok()).RoomId);
    }

    [Fact]
    public async Task A_closed_room_stays_readable_and_an_archived_one_only_to_the_organization()
    {
        var partner = await PartnerAsync();
        var room = await OpenRoomAsync(World.ReaderA, partner);
        var id = await WriteAsync(submit: true);
        await PutAsync(room, id);

        await MoveAsync(room, DealRoomState.Closed);
        Assert.True(await OpensAsync(Member(World.ReaderA), id));
        Assert.True(await OpensAsync(Guest(partner), id));
        Refused("deal_room_closed", await Member(Lead).SendAsync(new AddDealRoomDocumentCommand(room, await WriteAsync(submit: true))));
        Refused("deal_room_closed", await Member(Lead).SendAsync(new UpdateDealRoomDocumentCommand(room, id, null, 1)));

        await MoveAsync(room, DealRoomState.Archived);
        Assert.True(await OpensAsync(Member(World.ReaderA), id));
        Assert.False(await OpensAsync(Guest(partner), id));

        // What should not be there is taken out of a room in any state.
        Done(await Member(Lead).SendAsync(new RemoveDealRoomDocumentCommand(room, id)));
        Assert.False(await OpensAsync(Member(World.ReaderA), id));
    }

    [Fact]
    public async Task A_lead_puts_there_only_a_document_of_their_own_and_once()
    {
        var room = await OpenRoomAsync(World.ReaderA);
        var own = await WriteAsync(submit: true);
        var others = await RegisterAsync(true, World.SignerA);
        var asSigner = await RegisterAsync(true, Lead);

        Assert.Equal(ErrorType.NotFound, (await Member(Lead).SendAsync(new AddDealRoomDocumentCommand(room, others))).Failure());
        Refused("deal_room_document_unavailable", await Member(Lead).SendAsync(new AddDealRoomDocumentCommand(room, asSigner)));
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new AddDealRoomDocumentCommand(room, own))).Failure());

        Assert.Equal(own, Assert.Single((await Member(Lead).SendAsync(new ListDealRoomDocumentCandidatesQuery(room, null))).Ok()).DocumentId);
        await PutAsync(room, own);
        Refused("deal_room_document_taken", await Member(Lead).SendAsync(new AddDealRoomDocumentCommand(room, own)));
        Assert.Empty((await Member(Lead).SendAsync(new ListDealRoomDocumentCandidatesQuery(room, null))).Ok());
    }

    [Fact]
    public async Task The_author_of_a_document_takes_it_out_of_a_room_they_are_not_in()
    {
        var room = await OpenRoomAsync(World.ReaderA);
        var id = await RegisterAsync(true, World.SignerA);
        await PutDirectlyAsync(room, id);

        var told = Assert.Single((await Member(World.AuthorA).SendAsync(new ListRoomsOfDocumentQuery(id))).Ok());
        Assert.Equal((room, false), (told.RoomId, told.CanOpen));
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new RemoveDealRoomDocumentCommand(room, id))).Failure());
        Done(await Member(World.AuthorA).SendAsync(new RemoveDealRoomDocumentCommand(room, id)));
        Assert.False(await OpensAsync(Member(World.ReaderA), id));
    }

    [Fact]
    public async Task The_lead_orders_the_documents()
    {
        var room = await OpenRoomAsync();
        Guid[] ids = [await WriteAsync(submit: false, "А"), await WriteAsync(submit: false, "Б"), await WriteAsync(submit: false, "В")];
        foreach (var id in ids)
        {
            await PutAsync(room, id);
        }

        Done(await Member(Lead).SendAsync(new UpdateDealRoomDocumentCommand(room, ids[2], null, 1)));
        var items = (await Member(Lead).SendAsync(new ListDealRoomDocumentsQuery(room))).Ok().Items;
        Assert.Equal(new[] { ids[2], ids[0], ids[1] }, items.Select(static i => i.DocumentId));
        Assert.Equal([1, 2, 3], items.Select(static i => i.Position));

        // A deleted document leaves the room with its row.
        Done(await Member(Lead).SendAsync(new DeleteDocumentCommand(ids[0])));
        Assert.Equal(2, (await Member(Lead).SendAsync(new ListDealRoomDocumentsQuery(room))).Ok().Items.Count);
    }

    [Fact]
    public async Task A_room_holds_a_limited_number_of_documents()
    {
        var room = await OpenRoomAsync();
        for (var i = 0; i < DealRoomDocument.MaxPerRoom - 1; i++)
        {
            await PutDirectlyAsync(room, await WriteAsync(submit: false));
        }

        await PutAsync(room, await WriteAsync(submit: false));
        Refused("deal_room_document_limit", await Member(Lead).SendAsync(new AddDealRoomDocumentCommand(room, await WriteAsync(submit: false))));
    }

    /// <summary>
    /// Whether a person opens a document: by the card and by the register's rule alike.
    /// </summary>
    /// <param name="session">The person.</param>
    /// <param name="id">The document.</param>
    /// <returns>Whether they do.</returns>
    private static async Task<bool> OpensAsync(DocumentWorld.Session session, Guid id)
    {
        var opens = (await session.SendAsync(new GetDocumentQuery(id))).IsSuccess;
        var visible = await session.Get<DocumentVisibility>().FilterVisibleAsync(session.Get<OrganizationDbContext>().Documents.AsNoTracking(), Token);
        Assert.Equal(opens, await visible.AnyAsync(d => d.Id == id, Token));
        return opens;
    }

    /// <summary>
    /// Registers a document of the lead, for signer A.
    /// </summary>
    /// <param name="submit">Whether to send it at once.</param>
    /// <param name="title">The title.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> WriteAsync(bool submit, string title = "Договір постачання")
        => (await Member(Lead).SendAsync(Create([World.SignerA], submit, title: title))).Ok();

    /// <summary>
    /// Puts a document into a room as its lead.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="id">The document.</param>
    /// <returns>A task.</returns>
    private async Task PutAsync(Guid room, Guid id) => Done(await Member(Lead).SendAsync(new AddDealRoomDocumentCommand(room, id)));

    /// <summary>
    /// Writes a document, and people, into a room past its rules.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="id">The document.</param>
    /// <param name="people">The people.</param>
    /// <returns>A task.</returns>
    private Task PutDirectlyAsync(Guid room, Guid id, params User[] people)
        => FillAsync<object>([
            new DealRoomDocument(room, id, Lead.Id, 1, World.Clock.Now),
            .. people.Select(p => new DealRoomMember(room, p.Id, DealRoomRole.Member, Lead.Id, World.Clock.Now)),
        ]);
}
