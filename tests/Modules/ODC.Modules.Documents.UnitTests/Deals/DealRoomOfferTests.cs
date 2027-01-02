using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Commands.AcceptDealRoomOffer;
using ODC.Modules.Documents.Deals.Commands.DeclineDealRoomOffer;
using ODC.Modules.Documents.Deals.Commands.OfferDealRoomFile;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Modules.Documents.Deals.Queries.DownloadDealRoomOffer;
using ODC.Modules.Documents.Deals.Queries.GetDealRoomTimeline;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomOffers;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Deals;

/// <summary>
/// The files the members of a deal room offer: what is refused, who reads them, and what becomes of them.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DealRoomOfferTests(PostgresDatabase database) : DealRoomTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_guest_offers_a_file_which_only_they_and_the_leads_open()
    {
        var partner = await PartnerAsync();
        var room = await OpenRoomAsync(World.ReaderA, partner);

        var offer = (await Guest(partner).SendAsync(new OfferDealRoomFileCommand(room, Upload("protocol.pdf")))).Ok();

        var stored = Assert.Single(World.Files.Stored);
        Assert.StartsWith(DealRoomOffers.Category, stored.Key, StringComparison.Ordinal);
        Assert.Contains(AuditActions.DealRoomOfferMade, World.Audit.Actions());
        Assert.False(await World.Db.Documents.AnyAsync(Token));
        foreach (var session in new[] { Guest(partner), Member(Lead) })
        {
            var file = (await session.SendAsync(new DownloadDealRoomOfferQuery(room, offer))).Ok();
            await file.Content.DisposeAsync();
            Assert.Equal("protocol.pdf", file.FileName);
        }

        var told = (await Member(World.ReaderA).SendAsync(new ListDealRoomOffersQuery(room))).Ok();
        var shown = Assert.Single(told.Items);
        Assert.Equal(("protocol.pdf", partner.Id, false, false, false), (shown.FileName, shown.SubmittedBy.Id, shown.CanDownload, shown.CanDecline, shown.CanAccept));
        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new DownloadDealRoomOfferQuery(room, offer))).Failure());
        var toLead = Assert.Single((await Member(Lead).SendAsync(new ListDealRoomOffersQuery(room))).Ok().Items);
        Assert.Equal((true, true, true), (toLead.CanDownload, toLead.CanDecline, toLead.CanAccept));
    }

    [Fact]
    public async Task A_file_no_document_could_have_is_refused_and_leaves_nothing()
    {
        var room = await OpenRoomAsync(World.ReaderA);
        var member = Member(World.ReaderA);

        Assert.Equal(ErrorType.Validation, (await member.SendAsync(new OfferDealRoomFileCommand(room, null))).Failure());
        Assert.Equal(ErrorType.Validation, (await member.SendAsync(new OfferDealRoomFileCommand(room, Upload("setup.exe", "MZ")))).Failure());
        Assert.Equal(ErrorType.Validation, (await member.SendAsync(new OfferDealRoomFileCommand(room, Upload(length: DocumentFileRules.MaxDocumentSize + 1)))).Failure());
        Assert.Equal("file_content_mismatch", (await member.SendAsync(new OfferDealRoomFileCommand(room, Upload("order.pdf", "no PDF at all")))).Error?.Code);

        World.StorageQuotas.DocumentsPersonMegabytes = 0;
        Assert.Equal(StorageQuota.ErrorCode, (await member.SendAsync(new OfferDealRoomFileCommand(room, Upload()))).Error?.Code);
        World.StorageQuotas.DocumentsPersonMegabytes = 100;

        World.Scanner.IsConfigured = true;
        World.Scanner.Answer = ScanResult.Unavailable("clamd did not answer in time");
        Assert.Equal(UploadScan.UnavailableCode, (await member.SendAsync(new OfferDealRoomFileCommand(room, Upload()))).Error?.Code);

        Assert.Empty(World.Files.Stored);
        Assert.False(await World.Db.DealRoomOffers.AnyAsync(Token));
        Assert.False(await World.Db.Set<StorageReservation>().AnyAsync(Token));
    }

    [Fact]
    public async Task Only_a_member_of_an_open_room_offers()
    {
        var room = await OpenRoomAsync(World.ReaderA);

        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new OfferDealRoomFileCommand(room, Upload()))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(Keeper).SendAsync(new OfferDealRoomFileCommand(room, Upload()))).Failure());

        await MoveAsync(room, DealRoomState.Closed);
        Assert.Equal("deal_room_closed", (await Member(World.ReaderA).SendAsync(new OfferDealRoomFileCommand(room, Upload()))).Error?.Code);
    }

    [Fact]
    public async Task The_files_that_wait_are_limited_by_their_number_and_their_size()
    {
        var room = await OpenRoomAsync(World.ReaderA);
        await FillAsync(Enumerable.Range(1, DealRoomOffer.MaxPending).Select(i => Waiting(room, World.ReaderA, $"deals/{i}", 1)));
        Assert.Equal("deal_room_offer_limit", (await Member(World.ReaderA).SendAsync(new OfferDealRoomFileCommand(room, Upload()))).Error?.Code);

        var another = await OpenRoomAsync(World.ReaderA);
        await FillAsync([Waiting(another, World.ReaderA, "deals/large", DealRoomOffer.MaxPendingBytes)]);
        Assert.Equal("deal_room_offer_limit", (await Member(World.ReaderA).SendAsync(new OfferDealRoomFileCommand(another, Upload()))).Error?.Code);
    }

    [Fact]
    public async Task An_accepted_file_becomes_a_draft_of_the_lead()
    {
        var partner = await PartnerAsync();
        var room = await OpenRoomAsync(partner);
        var offer = await OfferAsync(Guest(partner), room);

        var id = (await Member(Lead).SendAsync(Acceptance(room, offer))).Ok();

        World.Db.ChangeTracker.Clear();
        var document = await World.Db.Documents.SingleAsync(d => d.Id == id, Token);
        Assert.Equal((Lead.Id, DocumentStatus.Draft, "Протокол розбіжностей", "protocol.pdf"), (document.AuthorId, document.Status, document.Title, document.File.FileName));
        Assert.Equal(document.File.StorageKey, Assert.Single(World.Files.Stored).Key);
        Assert.Equal(id, (await World.Db.DealRoomDocuments.SingleAsync(Token)).DocumentId);
        var kept = await World.Db.DealRoomOffers.SingleAsync(Token);
        Assert.Equal((DealOfferState.Accepted, partner.Id), (kept.State, kept.SubmittedById));
        Assert.Equal(id, kept.DocumentId);
        Assert.Null(kept.StorageKey);
        Assert.Contains(AuditActions.DealRoomOfferAccepted, World.Audit.Actions());

        // The guest learns that it was accepted; the draft is the organization's own until it is sent.
        var told = Assert.Single((await Guest(partner).SendAsync(new ListDealRoomOffersQuery(room))).Ok().Items);
        Assert.Equal(DealOfferState.Accepted, told.State);
        Assert.Null(told.DocumentId);
        Assert.Equal("deal_room_offer_decided", (await Member(Lead).SendAsync(Acceptance(room, offer))).Error?.Code);
        Assert.Equal("deal_room_offer_decided", (await Member(Lead).SendAsync(new DeclineDealRoomOfferCommand(room, offer, "Пізно"))).Error?.Code);
    }

    [Fact]
    public async Task A_refused_document_leaves_the_file_waiting()
    {
        var room = await OpenRoomAsync(World.ReaderA);
        var offer = await OfferAsync(Member(World.ReaderA), room);

        // The division B is none the lead writes in.
        Assert.Equal(ErrorType.Validation, (await Member(Lead).SendAsync(Acceptance(room, offer) with { OrganizationUnitId = World.World.B.Id })).Failure());

        Assert.False(await World.Db.Documents.AnyAsync(Token));
        Assert.True((await Member(Lead).SendAsync(Acceptance(room, offer))).IsSuccess);
    }

    [Fact]
    public async Task A_declined_file_is_deleted_and_its_reason_told_to_its_submitter()
    {
        var room = await OpenRoomAsync(World.ReaderA, World.SignerA);
        var offer = await OfferAsync(Member(World.ReaderA), room);
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new DeclineDealRoomOfferCommand(room, offer, "Ні"))).Failure());

        Done(await Member(Lead).SendAsync(new DeclineDealRoomOfferCommand(room, offer, "Немає додатка 2")));

        Assert.Empty(World.Files.Stored);
        Assert.Equal("Немає додатка 2", Assert.Single((await Member(World.ReaderA).SendAsync(new ListDealRoomOffersQuery(room))).Ok().Items).Reason);
        Assert.Null(Assert.Single((await Member(World.SignerA).SendAsync(new ListDealRoomOffersQuery(room))).Ok().Items).Reason);
        Assert.Equal(ErrorType.NotFound, (await Member(Lead).SendAsync(new DownloadDealRoomOfferQuery(room, offer))).Failure());
    }

    [Fact]
    public async Task A_file_a_lead_makes_a_document_of_waits_for_them()
    {
        var room = await OpenRoomAsync(World.ReaderA);
        var offer = await OfferAsync(Member(World.ReaderA), room);
        Assert.True((await Member(Lead).Get<DealRoomOffers>().HoldAsync(room, offer, Token)).IsSuccess);

        Assert.Equal("deal_room_offer_decided", (await Member(Lead).SendAsync(Acceptance(room, offer))).Error?.Code);
        Assert.Equal("deal_room_offer_decided", (await Member(Lead).SendAsync(new DeclineDealRoomOfferCommand(room, offer, "Ні"))).Error?.Code);

        // A process that died meanwhile keeps nobody waiting for long.
        Pass(DealRoomOffer.DecisionLease + TimeSpan.FromSeconds(1));
        Assert.True((await Member(Lead).SendAsync(Acceptance(room, offer))).IsSuccess);
    }

    [Fact]
    public async Task A_file_nobody_decided_on_goes_after_thirty_days()
    {
        var room = await OpenRoomAsync(World.ReaderA);
        _ = await OfferAsync(Member(World.ReaderA), room);
        Pass(DealRoomOffer.Lifetime - TimeSpan.FromHours(1));
        Assert.Equal(0, await Member(Lead).Get<DealRoomOfferExpiry>().SweepAsync(Token));

        Pass(TimeSpan.FromHours(1));
        Assert.Equal(1, await Member(Lead).Get<DealRoomOfferExpiry>().SweepAsync(Token));

        Assert.Empty(World.Files.Stored);
        Assert.False(await World.Db.DealRoomOffers.AnyAsync(Token));
        var line = (await Member(World.ReaderA).SendAsync(new GetDealRoomTimelineQuery(room))).Ok().Events.Items[0];
        Assert.Equal(DealRoomEventKind.OfferExpired, line.Kind);
        Assert.Equal("protocol.pdf", line.FileName);
        Assert.Null(line.Actor);
    }

    /// <summary>
    /// Offers a file.
    /// </summary>
    /// <param name="session">The member.</param>
    /// <param name="room">The room.</param>
    /// <returns>The offer.</returns>
    private static async Task<Guid> OfferAsync(DocumentWorld.Session session, Guid room)
        => (await session.SendAsync(new OfferDealRoomFileCommand(room, Upload("protocol.pdf")))).Ok();

    /// <summary>
    /// A file that waits for a decision, without anything stored.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="submitter">Who offers it.</param>
    /// <param name="storageKey">Where it would be stored.</param>
    /// <param name="size">Its size.</param>
    /// <returns>The offer.</returns>
    private DealRoomOffer Waiting(Guid room, User submitter, string storageKey, long size)
        => new(room, "file.pdf", "application/pdf", storageKey, size, new string('a', 64), submitter.Id, World.Clock.Now);

    /// <summary>
    /// The acceptance of a file by a lead of the HR division.
    /// </summary>
    /// <param name="room">The room.</param>
    /// <param name="offer">The offer.</param>
    /// <returns>The command.</returns>
    private AcceptDealRoomOfferCommand Acceptance(Guid room, Guid offer)
        => new(room, offer, "Протокол розбіжностей", BuiltInDocumentTypes.Order, World.World.AHr.Id);
}
