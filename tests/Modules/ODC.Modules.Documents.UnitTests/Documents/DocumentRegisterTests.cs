using System.IO.Compression;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;
using ODC.Modules.Documents.Documents.Register.Queries.ListRegisterPeople;
using ODC.Modules.Documents.Documents.Register.Queries.ListRegisterUnits;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The further filters of the register — the days, the author, the unit, a person on the route — and its export: they
/// only narrow what the person sees.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentRegisterTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task The_days_of_registration_are_kyiv_days_and_the_last_one_counts_whole()
    {
        // Half past midnight of 21 October in Kyiv is still the 20th in UTC.
        World.Clock.Now = new DateTimeOffset(2026, 10, 20, 21, 30, 0, TimeSpan.Zero);
        var first = await RegisterAsync();
        World.Clock.Now = new DateTimeOffset(2026, 10, 22, 20, 59, 0, TimeSpan.Zero);
        var second = await RegisterAsync();

        Assert.Equal(Sorted(first, second), await FindAsync(new ListDocumentsQuery { CreatedFrom = new DateOnly(2026, 10, 21) }));
        Assert.Equal([second], await FindAsync(new ListDocumentsQuery { CreatedFrom = new DateOnly(2026, 10, 22) }));
        Assert.Equal([first], await FindAsync(new ListDocumentsQuery { CreatedTo = new DateOnly(2026, 10, 21) }));
        Assert.Empty(await FindAsync(new ListDocumentsQuery { CreatedTo = new DateOnly(2026, 10, 20) }));
        Assert.Equal([second], await FindAsync(new ListDocumentsQuery { CreatedFrom = new DateOnly(2026, 10, 22), CreatedTo = new DateOnly(2026, 10, 22) }));
        Assert.Equal(Sorted(first, second), await FindAsync(new ListDocumentsQuery { CreatedFrom = DateOnly.MinValue, CreatedTo = DateOnly.MaxValue }));
    }

    [Fact]
    public async Task A_search_takes_its_percent_sign_underscore_and_backslash_as_they_are()
    {
        var plain = await RegisterAsync();
        var marked = (await Member(World.AuthorA).SendAsync(Create([World.SignerA]) with { Title = @"Знижка 50%_до\кінця" })).Ok();

        Assert.Equal([marked], await FindAsync(new ListDocumentsQuery { Search = "50%" }));
        Assert.Equal([marked], await FindAsync(new ListDocumentsQuery { Search = "%_ДО" }));
        Assert.Equal([marked], await FindAsync(new ListDocumentsQuery { Search = @"до\к" }));
        Assert.Empty(await FindAsync(new ListDocumentsQuery { Search = "5_%" }));
        Assert.DoesNotContain(plain, await FindAsync(new ListDocumentsQuery { Search = "%" }));
    }

    [Fact]
    public async Task The_author_the_unit_with_those_under_it_and_the_participant_narrow_the_register_alone_and_together()
    {
        var ofA = await RegisterAsync(submit: true, World.SignerA);
        var ofS = (await Member(World.SignerS).SendAsync(Create([World.SignerA2], submit: true, unit: World.World.SDev.Id))).Ok();
        var world = World.World;

        Assert.Equal([ofA], await FindAsync(new ListDocumentsQuery { AuthorId = World.AuthorA.Id }));
        Assert.Equal([ofS], await FindAsync(new ListDocumentsQuery { AuthorId = World.SignerS.Id }));
        Assert.Equal([ofS], await FindAsync(new ListDocumentsQuery { UnitId = world.S.Id }));
        Assert.Equal([ofA], await FindAsync(new ListDocumentsQuery { UnitId = world.AHr.Id }));
        Assert.Equal(Sorted(ofA, ofS), await FindAsync(new ListDocumentsQuery { UnitId = world.A.Id }));
        Assert.Equal([ofA], await FindAsync(new ListDocumentsQuery { ParticipantId = World.SignerA.Id }));

        Assert.Equal([ofS], await FindAsync(new ListDocumentsQuery
        {
            UnitId = world.A.Id,
            AuthorId = World.SignerS.Id,
            ParticipantId = World.SignerA2.Id,
            CreatedFrom = new DateOnly(2026, 10, 1),
            Status = DocumentStatus.InSigning,
            TypeId = BuiltInDocumentTypes.Order,
            Search = "відпустки",
        }));
        Assert.Empty(await FindAsync(new ListDocumentsQuery { UnitId = world.S.Id, ParticipantId = World.SignerA.Id }));
        Assert.Empty(await FindAsync(new ListDocumentsQuery { UnitId = Guid.NewGuid() }));
    }

    [Fact]
    public async Task The_documents_left_out_are_neither_listed_nor_counted_and_the_page_stays_full()
    {
        var first = await RegisterAsync();
        var second = await RegisterAsync();
        var third = await RegisterAsync();

        Assert.Equal(Sorted(first, third), await FindAsync(new ListDocumentsQuery { Exclude = [second] }));
        Assert.Empty(await FindAsync(new ListDocumentsQuery { Exclude = [first, second, third, Guid.NewGuid()] }));
        Assert.Equal(Sorted(first, second, third), await FindAsync(new ListDocumentsQuery { Exclude = [] }));
        var page = (await Member(World.AuthorA).SendAsync(new ListDocumentsQuery { Exclude = [third], PageSize = 1 })).Ok();
        Assert.Equal((1, 2), (page.Items.Count, page.TotalCount));
        Assert.DoesNotContain(third, page.Items.Select(static d => d.Id));
    }

    [Fact]
    public async Task A_filter_never_shows_a_document_the_person_does_not_see()
    {
        var mine = await RegisterAsync(submit: true, World.SignerA);
        await RegisterAsync(submit: true, World.SignerA2);
        await RegisterAsync(submit: false, World.SignerA);

        Assert.Equal([mine], await FindAsync(new ListDocumentsQuery { AuthorId = World.AuthorA.Id }, World.SignerA));
        Assert.Equal([mine], await FindAsync(new ListDocumentsQuery { UnitId = World.World.A.Id }, World.SignerA));
        Assert.Empty(await FindAsync(new ListDocumentsQuery { ParticipantId = World.SignerA2.Id }, World.SignerA));
    }

    [Fact]
    public async Task The_participants_of_a_document_being_corrected_are_those_it_was_sent_to()
    {
        var id = await RegisterAsync(submit: true, World.SignerA, World.SignerA2);
        await RefuseAsync(id, World.SignerA);
        await CorrectAsync(id, "Таємна назва", submit: false, World.SignerA, World.SignerS);

        Assert.Equal([id], await FindAsync(new ListDocumentsQuery { ParticipantId = World.SignerA2.Id }, World.SignerA));
        Assert.Empty(await FindAsync(new ListDocumentsQuery { ParticipantId = World.SignerS.Id }, World.SignerA));
        Assert.Equal([id], await FindAsync(new ListDocumentsQuery { ParticipantId = World.SignerS.Id }, World.AuthorA));
        Assert.Empty(await Member(World.SignerA).SendAsync(new ListRegisterPeopleQuery("Гончар")));
    }

    [Fact]
    public async Task The_states_are_sorted_in_the_order_a_document_passes_through_them_in_the_archive_by_the_former_one()
    {
        var signed = await RegisterAsync(submit: true, World.SignerA);
        (await SignAsync(World.SignerA, signed)).Ok();
        var approved = (await Member(World.AuthorA).SendAsync(Create([], submit: true) with { Stages = [RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve))] })).Ok();
        var sending = (await GetAsync(World.SignerA, approved)).SubmittedAt!.Value;
        Assert.True((await Member(World.SignerA).SendAsync(new ApproveDocumentCommand(approved, sending, null))).IsSuccess);
        var refused = await RegisterAsync(submit: true, World.SignerA);
        await RefuseAsync(refused, World.SignerA);
        var waiting = await RegisterAsync(submit: true, World.SignerA);
        var first = await RegisterAsync(submit: false, World.SignerA);
        var second = await RegisterAsync(submit: false, World.SignerA);
        var drafts = Sorted(first, second);

        // Documents of one state keep one order among themselves, whichever way the states go.
        Assert.Equal([.. drafts, waiting, refused, approved, signed], await OrderAsync("status", descending: false, DocumentScope.Authored, World.AuthorA));
        Assert.Equal([signed, approved, refused, waiting, .. drafts], await OrderAsync("status", descending: true, DocumentScope.Authored, World.AuthorA));

        foreach (var id in new[] { approved, signed, refused })
        {
            Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(id, DocumentStatus.Archived))).IsSuccess);
        }

        Assert.Equal([refused, approved, signed], await OrderAsync("status", descending: false, DocumentScope.Archive, World.AuthorA));
        Assert.Equal([signed, approved, refused], await OrderAsync("status", descending: true, DocumentScope.Archive, World.AuthorA));
    }

    [Fact]
    public async Task The_register_is_sorted_by_the_name_of_the_author()
    {
        var ofS = (await Member(World.SignerS).SendAsync(Create([World.SignerA2], submit: true, unit: World.World.SDev.Id))).Ok();
        var first = await RegisterAsync(submit: true, World.SignerA);
        var second = await RegisterAsync(submit: true, World.SignerA);
        var ofA = Sorted(first, second);

        Assert.Equal([.. ofA, ofS], await OrderAsync("author", descending: false, DocumentScope.Accessible, World.AuditorB));
        Assert.Equal([ofS, .. ofA], await OrderAsync("author", descending: true, DocumentScope.Accessible, World.AuditorB));
    }

    [Fact]
    public async Task The_register_is_sorted_by_how_many_have_acted_the_newest_first_among_equal_ones()
    {
        var both = await RegisterAsync(submit: true, World.SignerA, World.SignerA2);
        (await SignAsync(World.SignerA, both)).Ok();
        (await SignAsync(World.SignerA2, both)).Ok();
        var one = await RegisterAsync(submit: true, World.SignerA, World.SignerA2);
        (await SignAsync(World.SignerA, one)).Ok();
        var older = await RegisterAsync();
        Pass(TimeSpan.FromMinutes(1));
        var newer = await RegisterAsync();

        Assert.Equal([newer, older, one, both], await OrderAsync("signatures", descending: false, DocumentScope.Authored, World.AuthorA));
        Assert.Equal([both, one, newer, older], await OrderAsync("signatures", descending: true, DocumentScope.Authored, World.AuthorA));
    }

    [Fact]
    public async Task An_order_by_how_many_have_acted_tells_a_participant_nothing_of_a_correction()
    {
        var other = await RegisterAsync(submit: true, World.SignerA);
        Pass(TimeSpan.FromMinutes(1));
        var id = await RegisterAsync(submit: true, World.SignerA, World.SignerA2);
        (await SignAsync(World.SignerA, id)).Ok();
        await RefuseAsync(id, World.SignerA2);
        var corrected = await Member(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Таємна назва", null, BuiltInDocumentTypes.Memo, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id, World.SignerA2.Id), Cades, false, Upload("corrected.pdf", "%PDF-1.4 corrected")));
        Assert.True(corrected.IsSuccess, corrected.Error?.Message);

        // The participant is shown the version sent, with the signature it had, and the order follows that number: the new
        // name and the new file change nothing of it.
        Assert.Equal([other, id], await OrderAsync("signatures", descending: false, DocumentScope.Accessible, World.SignerA));
        Assert.Equal([id, other], await OrderAsync("signatures", descending: true, DocumentScope.Accessible, World.SignerA));
        var shown = (await Member(World.SignerA).SendAsync(new ListDocumentsQuery { Scope = DocumentScope.Accessible, SortBy = "signatures", Descending = true })).Ok().Items;
        Assert.Equal([(id, 1), (other, 0)], shown.Select(static d => (d.Id, d.SignedCount)));
        Assert.DoesNotContain(shown, static d => d.Title == "Таємна назва");

        // The author's list goes by the number it shows too: a step stays done until the document is sent again.
        var own = (await Member(World.AuthorA).SendAsync(new ListDocumentsQuery { Scope = DocumentScope.Authored, SortBy = "signatures" })).Ok().Items;
        Assert.Equal([.. own.OrderBy(static d => d.SignedCount).Select(static d => d.Id)], own.Select(static d => d.Id));
        Assert.Equal([other, id], own.Select(static d => d.Id));
    }

    [Fact]
    public async Task A_guest_filters_by_the_days_alone_and_is_offered_no_people_and_no_units()
    {
        var id = await RegisterAsync(submit: true, World.SignerB);
        var guest = Guest(World.SignerB);

        Assert.Equal([id], (await guest.SendAsync(new ListDocumentsQuery { CreatedFrom = new DateOnly(2026, 10, 1) })).Ok().Items.Select(static d => d.Id));
        Assert.Equal(ErrorType.Forbidden, (await guest.SendAsync(new ListDocumentsQuery { AuthorId = World.AuthorA.Id })).Failure());
        Assert.Equal(ErrorType.Forbidden, (await guest.SendAsync(new ListDocumentsQuery { UnitId = World.World.AHr.Id })).Failure());
        Assert.Equal(ErrorType.Forbidden, (await guest.SendAsync(new ListDocumentsQuery { ParticipantId = World.SignerB.Id })).Failure());
        Assert.Empty(await guest.SendAsync(new ListRegisterPeopleQuery("Автор")));
        Assert.Empty(await guest.SendAsync(new ListRegisterPeopleQuery(null, World.AuthorA.Id)));
        Assert.Empty(await guest.SendAsync(new ListRegisterUnitsQuery()));
        Assert.Equal(ErrorType.Forbidden, (await guest.SendAsync(new ExportDocumentsQuery(new ListDocumentsQuery(), RegisterFormat.Csv))).Failure());
    }

    [Fact]
    public async Task The_people_and_the_units_offered_are_those_of_the_documents_the_person_sees()
    {
        await RegisterAsync(submit: true, World.SignerA);
        await RegisterAsync(submit: true, World.SignerA2);

        var signer = Member(World.SignerA);
        Assert.Equal([World.AuthorA.Id], (await signer.SendAsync(new ListRegisterPeopleQuery("автор"))).Select(static p => p.Id));
        Assert.Empty(await signer.SendAsync(new ListRegisterPeopleQuery("Василенко")));
        Assert.Empty(await signer.SendAsync(new ListRegisterPeopleQuery("а")));
        Assert.Equal([World.AuthorA.Id], (await signer.SendAsync(new ListRegisterPeopleQuery(null, World.AuthorA.Id))).Select(static p => p.Id));
        Assert.Empty(await signer.SendAsync(new ListRegisterPeopleQuery(null, World.SignerA2.Id)));

        var units = await signer.SendAsync(new ListRegisterUnitsQuery());
        Assert.Equal([(World.World.A.Id, 0), (World.World.AHr.Id, 1)], units.Select(static u => (u.Id, u.Depth)));
    }

    [Fact]
    public async Task The_csv_export_holds_what_the_filters_find_and_neutralizes_formulas()
    {
        (await Member(World.AuthorA).SendAsync(Create([World.SignerA], submit: true, title: "=HYPERLINK(\"https://example.com\")"))).Ok();
        (await Member(World.AuthorA).SendAsync(Create([World.SignerA], submit: false, title: "Чернетка наказу"))).Ok();

        var text = await TextOfAsync((await ExportAsync(new ListDocumentsQuery { Status = DocumentStatus.InSigning }, RegisterFormat.Csv)).Ok());

        Assert.Contains("'=HYPERLINK", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"=HYPERLINK", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Чернетка наказу", text, StringComparison.Ordinal);
        Assert.Contains("Бондар Богдан — очікується", text, StringComparison.Ordinal);
        Assert.Contains("21.10.2026 13:00", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_workbook_is_a_package_with_the_title_as_text()
    {
        (await Member(World.AuthorA).SendAsync(Create([World.SignerA], submit: true, title: "Наказ <1> & додаток"))).Ok();

        var file = (await ExportAsync(new ListDocumentsQuery(), RegisterFormat.Xlsx)).Ok();
        Assert.EndsWith(".xlsx", file.FileName, StringComparison.Ordinal);
        using var buffer = new MemoryStream();
        await using (var content = file.Content)
        {
            await content.CopyToAsync(buffer, Token);
        }

        buffer.Position = 0;
        await using var package = new ZipArchive(buffer, ZipArchiveMode.Read);
        var sheet = Assert.Single(package.Entries, static e => e.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal));
        await using var stream = await sheet.OpenAsync(Token);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var xml = await reader.ReadToEndAsync(Token);
        Assert.Contains("Наказ &lt;1&gt; &amp; додаток", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("<f>", xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_export_is_audited_with_its_filters_and_never_with_the_searched_text()
    {
        await RegisterAsync();

        (await ExportAsync(new ListDocumentsQuery { Search = "відпустки", AuthorId = World.AuthorA.Id }, RegisterFormat.Csv)).Ok();

        var details = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.DocumentsExported).Details;
        Assert.Contains(World.AuthorA.Id.ToString(), details, StringComparison.Ordinal);
        Assert.DoesNotContain("відпустки", details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_export_of_more_documents_than_a_file_takes_is_refused()
    {
        var id = await RegisterAsync();

        // Copies of the document's row, made by the database (a request for each would take minutes); the names of the
        // columns come from the model.
        var columns = Dated.Model.FindEntityType(typeof(Document))!.GetTableMappings().First().Table.Columns.Select(static c => c.Name).Where(static c => c != "xmin").ToList();
        var values = columns.Select(static c => c switch
        {
            "id" => "gen_random_uuid()",
            "registration_number" => "'X/' || n",
            _ => $"d.{c}",
        });
        var statement = $"INSERT INTO documents ({string.Join(", ", columns)}) SELECT {string.Join(", ", values)} FROM documents d CROSS JOIN generate_series(1, {ExportDocumentsHandler.MaxRows}) n WHERE d.id = {{0}}";
        await Dated.Database.ExecuteSqlRawAsync(statement, [id], Token);

        var refused = await ExportAsync(new ListDocumentsQuery(), RegisterFormat.Csv);
        Assert.Equal(ExportDocumentsHandler.TooLargeErrorCode, refused.Error?.Code);
        Assert.DoesNotContain(AuditActions.DocumentsExported, World.Audit.Actions());
        Assert.True((await ExportAsync(new ListDocumentsQuery { Search = "2026/" }, RegisterFormat.Csv)).IsSuccess);
    }

    [Theory]
    [InlineData("Наказ", "Наказ")]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("  @cmd", "  '@cmd")]
    [InlineData("Іваненко; -2", "Іваненко; '-2")]
    [InlineData("\uFF1D1", "'\uFF1D1")]
    [InlineData(null, "")]
    public void A_value_that_would_begin_a_formula_is_written_as_text(string? value, string expected)
        => Assert.Equal(expected, RegisterSheet.Neutralize(value));

    /// <summary>
    /// The identifiers in order, to compare them whatever the order of the rows.
    /// </summary>
    /// <param name="ids">The identifiers.</param>
    /// <returns>The sorted identifiers.</returns>
    private static IReadOnlyList<Guid> Sorted(params Guid[] ids) => [.. ids.Order()];

    /// <summary>
    /// Reads an exported file as text.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The text.</returns>
    private static async Task<string> TextOfAsync(DownloadableFile file)
    {
        await using var content = file.Content;
        using var reader = new StreamReader(content, Encoding.UTF8);
        return await reader.ReadToEndAsync(Token);
    }

    /// <summary>
    /// Finds documents with the filters.
    /// </summary>
    /// <param name="query">The filters.</param>
    /// <param name="user">Who looks (the auditor, who sees every document, when not given).</param>
    /// <returns>The sorted identifiers.</returns>
    private async Task<IReadOnlyList<Guid>> FindAsync(ListDocumentsQuery query, User? user = null)
        => Sorted([.. (await Member(user ?? World.AuditorB).SendAsync(query)).Ok().Items.Select(static d => d.Id)]);

    /// <summary>
    /// The documents of a section in the order of a column.
    /// </summary>
    /// <param name="sortBy">The sort key.</param>
    /// <param name="descending">Whether the greatest comes first.</param>
    /// <param name="scope">The section.</param>
    /// <param name="user">The reader.</param>
    /// <returns>The identifiers in the order of the list.</returns>
    private async Task<IReadOnlyList<Guid>> OrderAsync(string sortBy, bool descending, DocumentScope scope, User user)
        => [.. (await Member(user).SendAsync(new ListDocumentsQuery { Scope = scope, SortBy = sortBy, Descending = descending })).Ok().Items.Select(static d => d.Id)];

    /// <summary>
    /// Exports the register as the auditor.
    /// </summary>
    /// <param name="filter">The filters.</param>
    /// <param name="format">The format.</param>
    /// <returns>The file.</returns>
    private Task<Result<DownloadableFile>> ExportAsync(ListDocumentsQuery filter, RegisterFormat format)
        => Member(World.AuditorB).SendAsync(new ExportDocumentsQuery(filter, format));
}
