using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Commands.AddDealRoomDocument;
using ODC.Modules.Documents.Deals.Commands.RemoveDealRoomDocument;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Dtos;
using ODC.Modules.Documents.Deals.Queries.ExportDealRoomTimeline;
using ODC.Modules.Documents.Deals.Queries.GetDealRoomTimeline;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Deals;

/// <summary>
/// The timeline of a deal room: the events of the room among those of its documents, each member's only since they joined,
/// and its file.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DealRoomTimelineTests(PostgresDatabase database) : DealRoomTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task The_events_of_the_room_and_of_its_documents_are_one_line_of_time()
    {
        var room = await OpenRoomAsync();
        Pass(TimeSpan.FromHours(1));
        await JoinAsync(room, World.ReaderA);
        Pass(TimeSpan.FromHours(1));
        var id = (await Member(Lead).SendAsync(Create([World.SignerA]))).Ok();
        Done(await Member(Lead).SendAsync(new AddDealRoomDocumentCommand(room, id)));

        // The members are not told of a draft they do not see.
        Assert.DoesNotContain(await LinesAsync(Member(World.ReaderA), room), static i => i.Kind == DealRoomEventKind.DocumentAdded);
        Assert.Contains(await LinesAsync(Member(Lead), room), static i => i.Kind == DealRoomEventKind.DocumentAdded);

        Pass(TimeSpan.FromHours(1));
        Done(await Member(Lead).SendAsync(await SendingAsync(id)));
        Pass(TimeSpan.FromHours(1));
        await RefuseAsync(id, World.SignerA);

        var items = await LinesAsync(Member(World.ReaderA), room);
        Assert.Equal(
            new (DealRoomEventKind?, DocumentHistoryEventType?)[]
            {
                (null, DocumentHistoryEventType.Refused),
                (null, DocumentHistoryEventType.Sent),
                (DealRoomEventKind.DocumentAdded, null),
                (DealRoomEventKind.MemberAdded, null),
            },
            items.Select(static i => (i.Kind, i.DocumentEvent)));
        Assert.Equal(World.SignerA.Id, items[0].Actor!.Id);
        Assert.Equal(id, items[0].DocumentId);
        Assert.Equal(World.ReaderA.Id, items[3].Person!.Id);
        Assert.Equal(DealRoomEventKind.Created, (await LinesAsync(Member(Lead), room))[^1].Kind);
    }

    [Fact]
    public async Task A_member_is_told_nothing_of_the_time_before_they_joined()
    {
        var partner = await PartnerAsync();
        var room = await OpenRoomAsync(World.ReaderA);
        var id = (await Member(Lead).SendAsync(Create([World.SignerA], submit: true))).Ok();
        Done(await Member(Lead).SendAsync(new AddDealRoomDocumentCommand(room, id)));
        Pass(TimeSpan.FromHours(1));
        await JoinAsync(room, partner);

        var told = (await Guest(partner).SendAsync(new GetDealRoomTimelineQuery(room))).Ok();
        Assert.Equal(World.Clock.Now, told.Since);
        Assert.Equal(DealRoomEventKind.MemberAdded, Assert.Single(told.Events.Items).Kind);

        Pass(TimeSpan.FromHours(1));
        await RefuseAsync(id, World.SignerA);
        Assert.Equal(DocumentHistoryEventType.Refused, (await LinesAsync(Guest(partner), room))[0].DocumentEvent);

        // Whoever keeps the deals of the unit reads them from the beginning.
        Assert.Equal(DealRoomEventKind.Created, (await LinesAsync(Member(Keeper), room))[^1].Kind);
        Assert.Equal(ErrorType.NotFound, (await Member(SecondLead).SendAsync(new GetDealRoomTimelineQuery(await OpenRoomOfSAsync()))).Failure());
    }

    [Fact]
    public async Task A_document_that_left_the_room_is_named_to_nobody_who_does_not_see_it()
    {
        var room = await OpenRoomAsync(World.ReaderA);
        var id = (await Member(Lead).SendAsync(Create([World.SignerA], submit: true))).Ok();
        Done(await Member(Lead).SendAsync(new AddDealRoomDocumentCommand(room, id)));
        Pass(TimeSpan.FromHours(1));
        Done(await Member(Lead).SendAsync(new RemoveDealRoomDocumentCommand(room, id)));
        await RefuseAsync(id, World.SignerA);

        var items = await LinesAsync(Member(World.ReaderA), room);
        var removed = Assert.Single(items, static i => i.Kind == DealRoomEventKind.DocumentRemoved);
        Assert.Null(removed.DocumentId);
        Assert.Null(removed.Title);
        Assert.DoesNotContain(items, static i => i.DocumentEvent is not null);
        Assert.Equal(id, Assert.Single(await LinesAsync(Member(Lead), room), static i => i.Kind == DealRoomEventKind.DocumentRemoved).DocumentId);
    }

    [Fact]
    public async Task The_pages_follow_one_another()
    {
        var room = await OpenRoomAsync();
        await FillAsync(Enumerable.Range(1, GetDealRoomTimelineHandler.PageSize + 5).Select(i => new DealRoomEvent(room, DealRoomEventKind.Reopened, Lead.Id, World.Clock.Now.AddMinutes(i))));

        var first = (await Member(Lead).SendAsync(new GetDealRoomTimelineQuery(room))).Ok().Events;
        var second = (await Member(Lead).SendAsync(new GetDealRoomTimelineQuery(room, 2))).Ok().Events;
        Assert.Equal(GetDealRoomTimelineHandler.PageSize, first.Items.Count);
        Assert.Equal(first.TotalCount - first.Items.Count, second.Items.Count);
        Assert.True(first.Items[^1].Moment > second.Items[0].Moment);
    }

    [Fact]
    public async Task The_file_holds_what_its_reader_sees()
    {
        var room = await OpenRoomAsync();
        Pass(TimeSpan.FromHours(1));
        await JoinAsync(room, World.ReaderA);

        var file = (await Member(World.ReaderA).SendAsync(new ExportDealRoomTimelineQuery(room, ReportFormat.Csv))).Ok();
        using var reader = new StreamReader(file.Content, Encoding.UTF8);
        var text = await reader.ReadToEndAsync(Token);
        Assert.Contains("Учасника додано до угоди", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Угоду створено", text, StringComparison.Ordinal);
        Assert.Contains(AuditActions.DealRoomTimelineExported, World.Audit.Actions());

        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new ExportDealRoomTimelineQuery(room, ReportFormat.Pdf))).Failure());
    }

    /// <summary>
    /// Reads the first page of a timeline.
    /// </summary>
    /// <param name="session">The reader.</param>
    /// <param name="room">The room.</param>
    /// <returns>The lines.</returns>
    private static async Task<IReadOnlyList<DealRoomTimelineItemDto>> LinesAsync(DocumentWorld.Session session, Guid room)
        => (await session.SendAsync(new GetDealRoomTimelineQuery(room))).Ok().Events.Items;

    /// <summary>
    /// Writes down a room of the subsidiary S.
    /// </summary>
    /// <returns>The room.</returns>
    private async Task<Guid> OpenRoomOfSAsync()
    {
        var room = new DealRoom("Угода S", null, World.World.SDev.Id, LeadOfS.Id);
        await FillAsync([room]);
        return room.Id;
    }
}
