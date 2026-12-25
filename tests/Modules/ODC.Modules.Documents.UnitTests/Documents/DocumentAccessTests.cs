using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Commands.RestoreDocument;
using ODC.Modules.Documents.Documents.Commands.SigningTurn;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Queries.DownloadDocumentFiles;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Home.Queries.GetDashboard;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// Who sees which document (OWASP API1: object-level access), the register's sections, filters and paging, the file
/// downloads and the editor's look-ups.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class DocumentAccessTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task The_author_and_the_signers_see_a_document_and_people_without_a_role_in_it_do_not()
    {
        var id = await CreateAsync(submit: true);

        Assert.True((await World.As(World.AuthorA).SendAsync(new GetDocumentQuery(id))).IsSuccess);
        Assert.True((await World.As(World.SignerA2).SendAsync(new GetDocumentQuery(id))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await World.As(World.ReaderA).SendAsync(new GetDocumentQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerB).SendAsync(new GetDocumentQuery(id))).Failure());

        // Taking the signing turn tells nobody outside the document that it exists (no "not awaiting you" conflict).
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerB).SendAsync(new BeginSigningTurnCommand(id))).Failure());

        // Without the permission to view documents the pipeline refuses before the data rules (the endpoint answers 403 too).
        Assert.Equal(ErrorType.Forbidden, (await World.As(World.OutsiderA).SendAsync(new GetDocumentQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.AuthorA).SendAsync(new GetDocumentQuery(Guid.NewGuid()))).Failure());
    }

    [Fact]
    public async Task Wider_viewing_permissions_open_the_documents_of_a_unit_an_organization_or_the_whole_cabinet()
    {
        var id = await CreateAsync(submit: false);

        Assert.True((await World.As(World.UnitViewerHr).SendAsync(new GetDocumentQuery(id))).IsSuccess);
        Assert.True((await World.As(World.RegistrarA).SendAsync(new GetDocumentQuery(id))).IsSuccess);
        Assert.True((await World.As(World.AuditorB).SendAsync(new GetDocumentQuery(id))).IsSuccess);
    }

    [Fact]
    public async Task A_viewer_sees_what_others_may_do_but_may_not_do_it()
    {
        var id = await CreateAsync(submit: true);

        var actions = (await GetAsync(World.AuditorB, id)).Actions;

        Assert.False(actions.CanEdit);
        Assert.False(actions.CanSign);
        Assert.False(actions.CanWithdraw);
        Assert.False(actions.CanDelete);
        Assert.False(actions.CanArchive);
    }

    [Fact]
    public async Task A_document_manager_may_delete_but_not_edit_a_document_of_another_author()
    {
        var id = await CreateAsync(submit: false);

        var actions = (await GetAsync(World.RegistrarA, id)).Actions;

        Assert.True(actions.CanDelete);
        Assert.False(actions.CanEdit);
        Assert.False(actions.CanSubmit);
    }

    [Fact]
    public async Task The_document_shows_the_route_with_positions_and_the_signatures()
    {
        var id = await CreateAsync(submit: true);
        (await SignAsync(World.SignerA, id)).Ok();

        var document = await GetAsync(World.AuthorA, id);

        Assert.Equal("Автор Анна", document.Author.FullName);
        Assert.Equal(World.World.AHr.Id, document.Unit.Id);
        Assert.Equal([(1, 1), (2, 1)], document.Stages.Select(static s => (s.Number, s.Participants.Count)));
        Assert.NotNull(document.Participants()[0].Position);
        Assert.Equal(SignerStatus.Signed, document.Participants()[0].Status);
        var signature = Assert.Single(document.Signatures);
        Assert.Equal(World.SignerA.Id, signature.UserId);
        Assert.Equal(SignatureFormat.CAdES, signature.Format);
        Assert.Equal(document.Signatures[0].Id, document.CombinedSignatureId);
    }

    [Fact]
    public async Task Each_section_of_the_register_lists_the_right_documents()
    {
        var awaiting = await CreateAsync(submit: true, signers: [World.SignerA]);
        var signed = await CreateAsync(submit: true, signers: [World.SignerA]);
        var later = await CreateAsync(submit: true, signers: [World.SignerA2, World.SignerA]);
        var draft = await CreateAsync(submit: false, signers: [World.SignerA]);
        (await SignAsync(World.SignerA, signed)).Ok();

        var signer = World.As(World.SignerA);
        Assert.Equal([awaiting], await IdsAsync(signer, new ListDocumentsQuery { Scope = DocumentScope.AwaitingMe }));
        Assert.Equal([signed], await IdsAsync(signer, new ListDocumentsQuery { Scope = DocumentScope.SignedByMe }));

        // The draft names the signer, but it was not sent to them (audit finding OBJ-09).
        Assert.Equal(new[] { awaiting, signed, later }.Order(), (await IdsAsync(signer, new ListDocumentsQuery { Scope = DocumentScope.Involved })).Order());
        Assert.Equal(new[] { awaiting, signed, later, draft }.Order(), (await IdsAsync(World.As(World.AuthorA), new ListDocumentsQuery { Scope = DocumentScope.Authored })).Order());
        Assert.Empty(await IdsAsync(World.As(World.ReaderA), new ListDocumentsQuery { Scope = DocumentScope.Accessible }));
        Assert.Equal(4, (await IdsAsync(World.As(World.AuditorB), new ListDocumentsQuery())).Count);

        var item = (await signer.SendAsync(new ListDocumentsQuery { Scope = DocumentScope.AwaitingMe })).Ok().Items.Single();
        Assert.Equal(ParticipantRole.Sign, item.AwaitedRole);
        Assert.Equal("Автор Анна", item.AuthorName);
        Assert.Equal(0, item.SignedCount);
        Assert.Equal(1, item.SignersCount);
    }

    [Fact]
    public async Task Archived_documents_are_listed_in_the_archive_alone_for_whoever_sees_them()
    {
        var kept = await CreateAsync(submit: true, signers: [World.SignerA]);
        var archived = await CreateAsync(submit: true, signers: [World.SignerA]);
        (await SignAsync(World.SignerA, kept)).Ok();
        (await SignAsync(World.SignerA, archived)).Ok();
        Assert.True((await World.As(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(archived, DocumentStatus.Archived))).IsSuccess);
        var signer = World.As(World.SignerA);
        var author = World.As(World.AuthorA);

        Assert.Equal([kept], await IdsAsync(author, new ListDocumentsQuery { Scope = DocumentScope.Authored }));
        Assert.Equal([kept], await IdsAsync(signer, new ListDocumentsQuery { Scope = DocumentScope.Involved }));
        Assert.Equal([kept], await IdsAsync(signer, new ListDocumentsQuery { Scope = DocumentScope.SignedByMe }));
        Assert.Equal([kept], await IdsAsync(author, new ListDocumentsQuery { Scope = DocumentScope.Accessible }));
        Assert.Equal([archived], await IdsAsync(author, new ListDocumentsQuery { Scope = DocumentScope.Archive }));
        Assert.Equal([archived], await IdsAsync(signer, new ListDocumentsQuery { Scope = DocumentScope.Archive }));
        Assert.Empty(await IdsAsync(World.As(World.ReaderA), new ListDocumentsQuery { Scope = DocumentScope.Archive }));
        Assert.Equal(DocumentStatus.Signed, (await author.SendAsync(new ListDocumentsQuery { Scope = DocumentScope.Archive })).Ok().Items.Single().ArchivedFrom);

        // The home page counts every signature of the month, and its list holds as many.
        Assert.Equal(2, (await IdsAsync(signer, new ListDocumentsQuery { Scope = DocumentScope.SignedByMe, SignedThisMonth = true })).Count);
        Assert.Equal(2, (await signer.SendAsync(new GetDashboardQuery())).SignedThisMonth);

        Assert.True((await World.As(World.AuthorA).SendAsync(new RestoreDocumentCommand(archived))).IsSuccess);
        Assert.Empty(await IdsAsync(World.As(World.AuthorA), new ListDocumentsQuery { Scope = DocumentScope.Archive }));
        Assert.Equal(2, (await IdsAsync(World.As(World.AuthorA), new ListDocumentsQuery { Scope = DocumentScope.Authored })).Count);
    }

    [Fact]
    public async Task The_register_filters_by_state_kind_and_text_and_pages_the_result()
    {
        var first = (await World.As(World.AuthorA).SendAsync(Create([World.SignerA], title: "Положення про архів"))).Ok();
        var second = (await World.As(World.AuthorA).SendAsync(Create([World.SignerA], submit: true, title: "Наказ про премію"))).Ok();
        await World.As(World.AuthorA).SendAsync(new CreateDocumentCommand("Службова записка", null, BuiltInDocumentTypes.Memo, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id), Cades, false, Upload()));
        var author = World.As(World.AuthorA);

        Assert.Equal([second], await IdsAsync(author, new ListDocumentsQuery { Scope = DocumentScope.Authored, Status = DocumentStatus.InSigning }));
        Assert.Equal(2, (await IdsAsync(author, new ListDocumentsQuery { Scope = DocumentScope.Authored, TypeId = BuiltInDocumentTypes.Order })).Count);
        Assert.Equal([first], await IdsAsync(author, new ListDocumentsQuery { Scope = DocumentScope.Authored, Search = "архів" }));
        Assert.Equal([second], await IdsAsync(author, new ListDocumentsQuery { Scope = DocumentScope.Authored, Search = "000002" }));

        var page = (await author.SendAsync(new ListDocumentsQuery { Scope = DocumentScope.Authored, Page = 2, PageSize = 2, SortBy = "title" })).Ok();
        Assert.Equal(3, page.TotalCount);
        Assert.Equal("Службова записка", Assert.Single(page.Items).Title);

        var descending = (await author.SendAsync(new ListDocumentsQuery { Scope = DocumentScope.Authored, SortBy = "number", Descending = true })).Ok();
        Assert.Equal(["2026/000003", "2026/000002", "2026/000001"], descending.Items.Select(static d => d.RegistrationNumber));
    }

    [Fact]
    public async Task Listing_needs_the_viewing_permission()
    {
        var result = await World.As(World.OutsiderA).SendAsync(new ListDocumentsQuery());

        Assert.Equal(ErrorType.Forbidden, result.Failure());
    }

    [Fact]
    public async Task The_file_is_downloaded_only_by_those_who_see_the_document()
    {
        var id = await CreateAsync(submit: true);

        var file = (await World.As(World.SignerA).SendAsync(new GetDocumentFileQuery(id))).Ok();
        using var reader = new StreamReader(file.Content);
        Assert.Equal("%PDF-1.4 document", await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
        Assert.Equal("order.pdf", file.FileName);
        Assert.Equal("application/pdf", file.ContentType);

        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerB).SendAsync(new GetDocumentFileQuery(id))).Failure());
    }

    [Fact]
    public async Task An_author_registers_documents_in_the_units_of_their_positions_and_a_manager_in_the_organization()
    {
        var clerk = await World.As(World.AuthorA).SendAsync(new ListAuthorUnitsQuery());
        var registrar = await World.As(World.RegistrarA).SendAsync(new ListAuthorUnitsQuery());

        Assert.Contains(clerk, u => u.Id == World.World.AHr.Id);
        Assert.DoesNotContain(clerk, u => u.Id == World.World.BProj.Id);
        Assert.Contains(registrar, u => u.Id == World.World.A.Id);
        Assert.Contains(registrar, u => u.Id == World.World.AHr.Id);
        Assert.DoesNotContain(registrar, u => u.Id == World.World.B.Id);
    }

    [Fact]
    public async Task Signers_are_searched_from_two_letters_among_active_users()
    {
        var author = World.As(World.AuthorA);

        Assert.Empty(await author.SendAsync(new ListSignerOptionsQuery("Б")));
        Assert.Contains(await author.SendAsync(new ListSignerOptionsQuery("Бонд")), u => u.Id == World.SignerA.Id);
        Assert.Contains(await author.SendAsync(new ListSignerOptionsQuery("signer.a2@")), u => u.Id == World.SignerA2.Id);

        World.SignerA.SetActive(false);
        World.World.Master.SaveChanges();
        Assert.DoesNotContain(await author.SendAsync(new ListSignerOptionsQuery("Бонд")), u => u.Id == World.SignerA.Id);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => World.As(World.ReaderA).SendAsync(new ListSignerOptionsQuery("Бонд")));
    }

    [Theory]
    [InlineData("Бондар Богдан")]
    [InlineData("Богдан Бондар")]
    [InlineData("  бонд   богд ")]
    public async Task A_signer_is_found_by_the_last_and_the_first_name_together(string term)
    {
        var author = World.As(World.AuthorA);

        Assert.Equal(World.SignerA.Id, Assert.Single(await author.SendAsync(new ListSignerOptionsQuery(term))).Id);
        Assert.Empty(await author.SendAsync(new ListSignerOptionsQuery("Бондар Невідомий")));
    }

    [Fact]
    public async Task The_address_of_a_signer_of_another_organization_is_shown_nowhere_and_not_spelled_by_its_parts()
    {
        // Audit finding OBJ-06: the draft and the pickers served the address of a guest the search of people hides.
        var token = TestContext.Current.CancellationToken;
        var id = await CreateAsync(submit: false, signers: [World.SignerA, World.SignerA2]);
        var world = World.World;
        world.WorksElsewhere(World.SignerA, world.B.Id);
        world.Master.Participations.Add(new Participation(World.SignerA.Id, world.A.Id, DateTimeOffset.UtcNow, admitted: true));
        await world.Master.SaveChangesAsync(token);
        (await world.Db.Members.Include(static m => m.Positions).SingleAsync(m => m.Id == World.SignerA.Id, token)).SetPositions([]);
        await world.Db.SaveChangesAsync(token);
        var author = World.As(World.AuthorA);

        var signers = (await author.SendAsync(new GetDocumentForEditQuery(id))).Ok().Stages.SelectMany(static s => s.Participants).Select(static p => p.Person!).ToList();
        var guest = signers.Single(s => s.Id == World.SignerA.Id);
        Assert.Equal((string.Empty, world.B.Name), (guest.Email, guest.Position));
        Assert.Equal(World.SignerA2.Email, signers.Single(s => s.Id == World.SignerA2.Id).Email);

        // Found by the name or the whole address, never by a part of it.
        Assert.Empty((await author.SendAsync(new ListSignerOptionsQuery("Бонд"))).Single(s => s.Id == World.SignerA.Id).Email);
        Assert.Empty((await author.SendAsync(new ListSignerOptionsQuery(World.SignerA.Email!))).Single(s => s.Id == World.SignerA.Id).Email);
        Assert.DoesNotContain(await author.SendAsync(new ListSignerOptionsQuery(World.SignerA.Email![..^4])), s => s.Id == World.SignerA.Id);
        Assert.Contains(await author.SendAsync(new ListSignerOptionsQuery(World.SignerA2.Email![..^4])), s => s.Id == World.SignerA2.Id && s.Email == World.SignerA2.Email);
    }

    [Fact]
    public async Task The_home_page_counts_the_documents_waiting_for_the_user_and_their_own()
    {
        await CreateAsync(submit: true, signers: [World.SignerA]);
        var signed = await CreateAsync(submit: true, signers: [World.SignerA]);
        await CreateAsync(submit: false, signers: [World.SignerA]);
        (await SignAsync(World.SignerA, signed)).Ok();

        var signer = await World.As(World.SignerA).SendAsync(new GetDashboardQuery());
        var author = await World.As(World.AuthorA).SendAsync(new GetDashboardQuery());

        Assert.Equal(1, signer.AwaitingMyDecision);
        Assert.Single(signer.Awaiting);
        Assert.Equal(1, signer.SignedThisMonth);
        Assert.Equal(1, author.MyDrafts);
        Assert.Equal(1, author.MyInSigning);

        // Each organization's part of the figures: here the only organization holds them all.
        Assert.Equal([new DashboardOrganizationDto(World.World.A.Id, World.World.A.Code, 1, 0, 0, 1, 0, 0, 0)], signer.Organizations);
        Assert.Equal([new DashboardOrganizationDto(World.World.A.Id, World.World.A.Code, 0, 1, 1, 0, 0, 0, 0)], author.Organizations);
    }

    [Fact]
    public async Task The_documents_signed_this_month_are_those_the_home_page_counts()
    {
        var earlier = await CreateAsync(submit: true, signers: [World.SignerA]);
        (await SignAsync(World.SignerA, earlier)).Ok();
        World.Clock.Now = World.Clock.Now.AddDays(40);
        var recent = await CreateAsync(submit: true, signers: [World.SignerA]);
        (await SignAsync(World.SignerA, recent)).Ok();

        var signer = World.As(World.SignerA);
        var signed = new ListDocumentsQuery { Scope = DocumentScope.SignedByMe };

        Assert.Equal(new[] { earlier, recent }.Order(), (await IdsAsync(signer, signed)).Order());
        Assert.Equal([recent], await IdsAsync(signer, signed with { SignedThisMonth = true }));
        Assert.Equal(1, (await signer.SendAsync(new GetDashboardQuery())).SignedThisMonth);
    }

    /// <summary>
    /// Lists the identifiers of a register page.
    /// </summary>
    /// <param name="session">The user's services.</param>
    /// <param name="query">The section, filters and paging.</param>
    /// <returns>The identifiers.</returns>
    private static async Task<List<Guid>> IdsAsync(DocumentWorld.Session session, ListDocumentsQuery query)
        => [.. (await session.SendAsync(query)).Ok().Items.Select(static d => d.Id)];
}
