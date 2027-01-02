using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;
using ODC.Modules.Documents.Documents.Search.Commands.RebuildSearchIndex;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Modules.Documents.Documents.Search.Dtos;
using ODC.Modules.Documents.Documents.Search.Persistence;
using ODC.Modules.Documents.Documents.Search.Queries.GetSearchIndex;
using ODC.Modules.Documents.Documents.Search.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The search in the texts of documents: the index follows the files, a word is found in any of its forms or by its
/// beginning, a phrase as it stands, and nobody finds a word of a file they are not shown.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class DocumentTextSearchTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task All_the_words_must_be_there_and_half_a_word_is_looked_for_by_its_beginning()
    {
        var lease = await AddAsync("Договір оренди приміщення №15/2026-А, орендар зобов’язаний платити.");
        _ = await AddAsync("Договір поставки обладнання.");
        Assert.Equal(2, await SearchIndex.RunAsync(World));

        Assert.Equal([lease], await FindAsync("ДОГОВ оренд"));
        Assert.Equal([lease], await FindAsync("15/2026"));
        Assert.Equal([lease], await FindAsync("зобов'язаний"));
        Assert.Empty(await FindAsync("оренди обладнання"));
        Assert.Empty(await FindAsync("ренди"));
        Assert.Equal(2, (await FindAsync("договір & | ! ( ) : * ' \\")).Count);
        Assert.Empty(await ListAsync(World.AuthorA, new ListDocumentsQuery { Search = "орендар" }));
        Assert.Equal([lease], (await ListAsync(World.AuthorA, new ListDocumentsQuery { Search = "орендар", Content = true, TypeId = BuiltInDocumentTypes.Order })).Select(static d => d.Id));
    }

    [Fact]
    public async Task A_word_is_found_in_any_of_its_forms_and_not_in_another_word()
    {
        var contract = await AddAsync("Строк дії договору закінчився минулого року.");
        var office = await AddAsync("Договірний відділ.");
        var kindergarten = await AddAsync("Путівки для дітей, п’яти осіб.");
        _ = await SearchIndex.RunAsync(World);

        Assert.Equal([contract], await FindAsync("договір"));
        Assert.Equal([contract], await FindAsync("договорами РІК"));
        Assert.Equal([contract], await FindAsync("дoгoвip"));
        Assert.Equal([kindergarten], await FindAsync("дитина п'ять"));
        Assert.Equal([office], await FindAsync("договірна"));

        // An asterisk, like half a word, asks for everything that begins so.
        Assert.Equal(new[] { contract, office }.Order(), (await FindAsync("догов*")).Order());
        Assert.Equal(new[] { contract, office }.Order(), (await FindAsync("догов")).Order());

        var row = Assert.Single(await ListAsync(World.AuthorA, new ListDocumentsQuery { Search = "договір", Content = true }));
        Assert.Equal("Строк дії \uE000договору\uE001 закінчився минулого року.", row.Snippet?.Text);
    }

    [Fact]
    public async Task A_word_is_found_in_either_of_its_spellings_and_far_into_a_long_text()
    {
        // PostgreSQL keeps the place of a word up to the 16 383rd of a text: a word is found past it, with an apostrophe too.
        var filler = string.Join(' ', Enumerable.Repeat("слово", 17_000));
        var old = await AddAsync("Проект рішення ради.");
        var late = await AddAsync($"{filler} Сторони виконали зобов’язання за новим проєктом.");
        _ = await SearchIndex.RunAsync(World);

        Assert.Equal(new[] { old, late }.Order(), (await FindAsync("проєкту")).Order());
        Assert.Equal(new[] { old, late }.Order(), (await FindAsync("проектів")).Order());
        Assert.Equal([late], await FindAsync("зобов'язань сторона"));
        Assert.Equal([old], await FindAsync("«проект рішення»"));

        // A phrase is looked for by the places of its words, so one that far is not found.
        Assert.Empty(await FindAsync("«сторони виконали»"));
    }

    [Fact]
    public async Task A_phrase_in_quotes_is_found_as_it_stands()
    {
        var phrase = await AddAsync("Звільнити на підставі наказу.");
        var apart = await AddAsync("Підставі наказу бракує: на жаль, на цьому все.");
        _ = await SearchIndex.RunAsync(World);

        Assert.Equal([phrase], await FindAsync("\"на підставі наказу\""));
        Assert.Equal([phrase], await FindAsync("«На підставі"));
        Assert.Equal(new[] { phrase, apart }.Order(), (await FindAsync("на підставі наказу")).Order());
        Assert.Empty(await FindAsync("«наказ»"));
    }

    [Fact]
    public async Task The_form_that_was_typed_comes_before_the_others()
    {
        var typed = await AddAsync("Рішення про кошторисом.");
        var other = await AddAsync("Рішення про кошториси.");
        _ = await SearchIndex.RunAsync(World);

        // The register puts a newer document first among equal ones, so both orders are asked for.
        Assert.Equal([typed, other], await FindAsync("кошторисом"));
        Assert.Equal([other, typed], await FindAsync("кошториси"));
    }

    [Fact]
    public async Task The_letters_a_scan_and_a_keyboard_mix_up_are_found_as_one()
    {
        // What a scan holds: «г» for «ґ» and a word of capitals in Latin letters; and what a person types the other way.
        var scan = await AddAsync("Гудзь Ганна, OPH 15, PHOKПП 1234567890");
        var typed = await AddAsync("Ґанок і ґрати, ОРН 16");
        _ = await SearchIndex.RunAsync(World);

        Assert.Equal([scan], await FindAsync("Ґудзь"));
        Assert.Equal([typed], await FindAsync("ганок грат"));
        Assert.Equal([scan], await FindAsync("рнокпп"));
        Assert.Equal(new[] { scan, typed }.Order(), (await FindAsync("орн")).Order());
        Assert.Equal(new[] { scan, typed }.Order(), (await FindAsync("OPH")).Order());
    }

    [Fact]
    public async Task The_best_match_comes_first_and_a_title_without_the_word_in_the_text_last()
    {
        var titled = await AddAsync("Нічого спільного.", title: "Кошторис");
        var often = await AddAsync("Кошторис. Кошторис робіт. Кошторис матеріалів. Кошторис.");
        var once = await AddAsync("Кошторис згадано один раз.");
        _ = await SearchIndex.RunAsync(World);

        var rows = await ListAsync(World.AuthorA, new ListDocumentsQuery { Search = "кошторис", Content = true });

        Assert.Equal([often, once, titled], rows.Select(static d => d.Id));
        Assert.Equal("\uE000Кошторис\uE001 згадано один раз.", rows[1].Snippet?.Text);
        Assert.Null(rows[2].Snippet);
    }

    [Fact]
    public async Task A_document_the_person_does_not_see_is_not_found()
    {
        _ = await AddAsync("Секретне слово.", submit: true, signers: [World.SignerA]);
        _ = await SearchIndex.RunAsync(World);

        _ = Assert.Single(await FindAsync("секретне", World.SignerA));
        Assert.Empty(await FindAsync("секретне", World.SignerA2));
        Assert.Empty(await FindAsync("секретне", World.SignerB));
    }

    [Fact]
    public async Task While_a_document_is_corrected_everybody_searches_the_version_they_are_shown()
    {
        var id = await AddAsync("Надіслано березень спільне.", submit: true, signers: [World.SignerA]);
        Assert.True((await World.As(World.SignerA).SendAsync(new RejectDocumentCommand(id, "Невірні дати"))).IsSuccess);
        World.Clock.Now += TimeSpan.FromMinutes(1);
        await CorrectAsync(id, "Виправлено квітень спільне.");
        Assert.Equal(2, await SearchIndex.RunAsync(World));

        Assert.Empty(await FindAsync("квітень", World.SignerA));
        Assert.Equal([id], await FindAsync("березень", World.SignerA));
        Assert.Equal([id], await FindAsync("квітень"));
        Assert.Empty(await FindAsync("березень"));

        // A word of both: the piece shown is of the reader's own version.
        Assert.Equal("Надіслано березень \uE000спільне\uE001.", Assert.Single(await ListAsync(World.SignerA, new ListDocumentsQuery { Search = "спільне", Content = true })).Snippet?.Text);
        Assert.Equal("Виправлено квітень \uE000спільне\uE001.", Assert.Single(await ListAsync(World.AuthorA, new ListDocumentsQuery { Search = "спільне", Content = true })).Snippet?.Text);

        // Sent again, the former version is nobody's: its text goes away.
        Assert.True((await World.As(World.AuthorA).SendAsync(await SendingAsync(id))).IsSuccess);
        Assert.Empty(await FindAsync("березень", World.SignerA));
        Assert.Equal([id], await FindAsync("квітень", World.SignerA));
        Assert.Equal(0, await SearchIndex.RunAsync(World));
        Assert.Equal("Виправлено квітень спільне.", Assert.Single(await TextsAsync()).Text);
    }

    [Fact]
    public async Task A_replaced_file_is_not_searched_by_its_former_text_even_before_the_index_follows()
    {
        var id = await AddAsync("Перша редакція.");
        _ = await SearchIndex.RunAsync(World);
        await CorrectAsync(id, "Друга версія.");

        Assert.Empty(await FindAsync("редакція"));
        Assert.Equal(DocumentTextStatus.Pending, (await GetAsync(World.AuthorA, id)).File.TextStatus);
        Assert.Equal(1, await SearchIndex.RunAsync(World));
        Assert.Equal([id], await FindAsync("версія"));
        Assert.Equal(DocumentTextStatus.Indexed, (await GetAsync(World.AuthorA, id)).File.TextStatus);
    }

    [Fact]
    public async Task A_guest_neither_searches_the_texts_nor_is_told_of_them()
    {
        var id = await AddAsync("Секретне слово.", submit: true, signers: [World.SignerA]);
        _ = await SearchIndex.RunAsync(World);
        var guest = World.As(World.SignerA, permissions: OrganizationPermissions.Participant, access: OrganizationAccess.Guest);

        Assert.Equal(ErrorType.Forbidden, (await guest.SendAsync(new ListDocumentsQuery { Search = "секретне", Content = true })).Error?.Type);
        Assert.Null((await guest.SendAsync(new GetDocumentQuery(id))).Ok().File.TextStatus);
    }

    [Fact]
    public async Task An_annex_is_found_through_its_main_document_and_as_a_row_of_its_own_when_annexes_are_shown()
    {
        var main = await AddAsync("Головний документ.");
        var annex = (await World.As(World.AuthorA).SendAsync(new AddAnnexCommand(main, Upload("annex.txt", "Графік відпусток."), "Додаток"))).Ok();
        _ = await SearchIndex.RunAsync(World);

        var row = Assert.Single(await ListAsync(World.AuthorA, new ListDocumentsQuery { Search = "графік", Content = true }));
        Assert.Equal((main, annex, "\uE000Графік\uE001 відпусток."), (row.Id, row.Snippet?.AnnexId, row.Snippet?.Text));
        Assert.NotNull(row.Snippet?.AnnexNumber);

        var own = Assert.Single(await ListAsync(World.AuthorA, new ListDocumentsQuery { Search = "графік", Content = true, ShowAnnexes = true }));
        Assert.Equal((annex, (Guid?)null), (own.Id, own.Snippet?.AnnexId));
    }

    [Fact]
    public async Task The_text_of_a_deleted_document_goes_with_it()
    {
        var id = await AddAsync("Чернетка.");
        _ = await SearchIndex.RunAsync(World);

        Assert.True((await World.As(World.AuthorA).SendAsync(new DeleteDocumentCommand(id))).IsSuccess);

        Assert.Empty(await TextsAsync());
    }

    [Fact]
    public async Task The_index_works_in_batches_and_leaves_an_organization_another_server_works_on()
    {
        _ = await AddAsync("Перший.");
        _ = await AddAsync("Другий.");
        _ = await AddAsync("Третій.");

        Assert.Equal(2, await SearchIndex.RunAsync(World, batchSize: 2));
        await using (var other = World.OpenContext())
        {
            await other.Database.OpenConnectionAsync(Token);
            _ = await other.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock({0x4F44_435F_5445_5854}) AS \"Value\"").SingleAsync(Token);
            Assert.Null(await SearchIndex.RunAsync(World));
            _ = await other.Database.SqlQuery<bool>($"SELECT pg_advisory_unlock({0x4F44_435F_5445_5854}) AS \"Value\"").SingleAsync(Token);
        }

        Assert.Equal(1, await SearchIndex.RunAsync(World));
        Assert.Equal(0, await SearchIndex.RunAsync(World));
    }

    [Fact]
    public async Task A_file_the_storage_does_not_give_is_tried_again_after_a_growing_pause()
    {
        var id = await AddAsync("Пізніше.");
        var broken = new DocumentWorld.HashingFileStorage();

        Assert.Equal(1, await SearchIndex.RunAsync(World, storage: broken));
        Assert.Equal(0, await SearchIndex.RunAsync(World));
        var row = Assert.Single(await TextsAsync());
        Assert.Equal((DocumentTextState.Failed, TextFailureCodes.Storage, 1), (row.State, row.FailureCode, row.Attempts));
        Assert.Equal(DocumentTextStatus.Pending, (await GetAsync(World.AuthorA, id)).File.TextStatus);

        World.Clock.Now += TimeSpan.FromMinutes(6);
        Assert.Equal(1, await SearchIndex.RunAsync(World));
        Assert.Equal([id], await FindAsync("пізніше"));
    }

    [Fact]
    public async Task A_document_deleted_while_its_file_is_read_leaves_neither_a_text_nor_a_failed_command()
    {
        var id = await AddAsync("Чернетка.");
        var failures = new FailedCommands();
        var log = new RecordingLogger<TextExtraction>();
        var storage = new MeanwhileStorage(World.Files) { AfterOpening = () => DeleteAsync(id) };

        Assert.Equal(1, await SearchIndex.RunAsync(World, storage: storage, log: log, interceptors: failures));

        Assert.Empty(await TextsAsync());
        Assert.Empty(failures.Messages);
        Assert.Empty(log.Messages);
        Assert.Equal(0, await SearchIndex.RunAsync(World));
    }

    [Fact]
    public async Task A_file_that_went_with_its_document_or_was_replaced_is_passed_over_without_a_warning()
    {
        var id = await AddAsync("Перша редакція.");
        var log = new RecordingLogger<TextExtraction>();

        var replaced = new MeanwhileStorage(World.Files) { BeforeOpening = () => CorrectAsync(id, "Друга версія.") };
        Assert.Equal(1, await SearchIndex.RunAsync(World, storage: replaced, log: log));
        Assert.Empty(await TextsAsync());

        // Nothing waits for a pause: the very next round reads the file the document has.
        Assert.Equal(1, await SearchIndex.RunAsync(World));
        Assert.Equal([id], await FindAsync("версія"));

        var draft = await AddAsync("Чернетка.");
        var deleted = new MeanwhileStorage(World.Files) { BeforeOpening = () => DeleteAsync(draft) };
        Assert.Equal(1, await SearchIndex.RunAsync(World, storage: deleted, log: log));
        Assert.Empty(log.Messages);
        Assert.Equal(id, Assert.Single(await TextsAsync()).DocumentId);
        Assert.Equal(0, await SearchIndex.RunAsync(World));
    }

    [Fact]
    public async Task A_file_its_document_still_names_is_a_lost_one_and_stays_a_warning()
    {
        _ = await AddAsync("Загублено.");
        var log = new RecordingLogger<TextExtraction>();

        Assert.Equal(1, await SearchIndex.RunAsync(World, storage: new DocumentWorld.HashingFileStorage(), log: log));

        Assert.Single(log.Messages);
        Assert.Equal(1, Assert.Single(await TextsAsync()).Attempts);
    }

    [Fact]
    public async Task A_text_with_too_many_words_for_the_index_is_cut_until_it_fits()
    {
        var words = string.Join(' ', Enumerable.Range(0, 130_000).Select(static n => $"w{n:x5}"));
        var id = await AddAsync(words);

        Assert.Equal(1, await SearchIndex.RunAsync(World));

        var text = Assert.Single(await TextsAsync());
        Assert.Equal((DocumentTextState.Indexed, true), (text.State, text.IsTruncated));
        Assert.Equal([id], await FindAsync("w00001"));
    }

    [Fact]
    public async Task A_manager_sees_the_state_of_the_index_and_has_it_made_anew_while_it_goes_on_answering()
    {
        var id = await AddAsync("Наказ про зміни.");
        _ = await AddAsync("ignored", name: "photo.docx", bytes: [0x50, 0x4B, 0x03, 0x04, 0x00]);
        var registrar = World.As(World.RegistrarA);
        Assert.Equal(new SearchIndexDto(0, 2, 0, 0, 0), (await registrar.SendAsync(new GetSearchIndexQuery())).Ok());
        _ = await SearchIndex.RunAsync(World);
        Assert.Equal(new SearchIndexDto(1, 0, 0, 0, 1), (await registrar.SendAsync(new GetSearchIndexQuery())).Ok());

        Assert.True((await registrar.SendAsync(new RebuildSearchIndexCommand())).IsSuccess);

        Assert.Equal(new SearchIndexDto(0, 2, 0, 0, 0), (await registrar.SendAsync(new GetSearchIndexQuery())).Ok());
        Assert.Contains(id, await FindAsync("зміни"));
        Assert.Contains(AuditActions.DocumentsReindexRequested, World.Audit.Actions());
        Assert.Equal(2, await SearchIndex.RunAsync(World));
        Assert.Equal(ErrorType.Forbidden, (await World.As(World.AuthorA).SendAsync(new RebuildSearchIndexCommand())).Error?.Type);
        Assert.Equal(ErrorType.Forbidden, (await World.As(World.AuthorA).SendAsync(new GetSearchIndexQuery())).Error?.Type);
    }

    [Fact]
    public async Task The_audit_trail_holds_neither_the_text_nor_what_was_searched()
    {
        _ = await AddAsync("Потаємне слово.");
        _ = await SearchIndex.RunAsync(World);
        var filter = new ListDocumentsQuery { Search = "потаємне", Content = true };

        (await World.As(World.AuditorB).SendAsync(new ExportDocumentsQuery(filter, ReportFormat.Csv))).Ok();

        var details = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.DocumentsExported).Details;
        Assert.Contains("пошук у тексті", details, StringComparison.Ordinal);
        Assert.DoesNotContain(World.Audit.Entries, static e => e.Details?.Contains("потаємне", StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public async Task A_new_file_wakes_the_index()
    {
        var session = World.As(World.AuthorA);
        (await session.SendAsync(Create([World.SignerA]))).Ok();

        Assert.Equal([World.World.A.Id], await session.Get<DocumentIndexQueue>().WaitAsync(TimeSpan.Zero, Token));
        Assert.Empty(await session.Get<DocumentIndexQueue>().WaitAsync(TimeSpan.Zero, Token));
    }

    /// <summary>
    /// Registers a text file as the author of A.
    /// </summary>
    /// <param name="text">Its text.</param>
    /// <param name="submit">Whether to send it for signing.</param>
    /// <param name="title">The title.</param>
    /// <param name="name">The name of the file.</param>
    /// <param name="bytes">The content in place of the text.</param>
    /// <param name="signers">The signers (signer A by default).</param>
    /// <returns>The document.</returns>
    private async Task<Guid> AddAsync(string text, bool submit = false, string title = "Документ", string name = "text.txt", byte[]? bytes = null, params User[] signers)
    {
        var file = bytes is null ? Upload(name, text) : new FileUpload(new MemoryStream(bytes), name, "application/octet-stream", bytes.Length);
        var id = (await World.As(World.AuthorA).SendAsync(Create(signers.Length > 0 ? signers : [World.SignerA], submit, file: file, title: title))).Ok();
        World.Clock.Now += TimeSpan.FromSeconds(1);
        return id;
    }

    /// <summary>
    /// Replaces the file of a document as its author.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="text">The new text.</param>
    /// <returns>A task.</returns>
    private async Task CorrectAsync(Guid id, string text)
    {
        var saved = await World.As(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Документ", null, BuiltInDocumentTypes.Memo, World.World.AHr.Id, RouteOf.Parallel(World.SignerA.Id), Cades, false, Upload("text.txt", text)));
        Assert.True(saved.IsSuccess, saved.Error?.Message);
    }

    /// <summary>
    /// Deletes a draft as its author.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>A task.</returns>
    private async Task DeleteAsync(Guid id)
        => Assert.True((await World.As(World.AuthorA).SendAsync(new DeleteDocumentCommand(id))).IsSuccess);

    /// <summary>
    /// Finds documents by their texts.
    /// </summary>
    /// <param name="search">The words.</param>
    /// <param name="user">Who searches (the author by default).</param>
    /// <returns>The documents.</returns>
    private async Task<List<Guid>> FindAsync(string search, User? user = null)
        => [.. (await ListAsync(user ?? World.AuthorA, new ListDocumentsQuery { Search = search, Content = true })).Select(static d => d.Id)];

    /// <summary>
    /// Reads the register as a person.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="query">The filters.</param>
    /// <returns>The rows.</returns>
    private async Task<IReadOnlyList<DocumentListItemDto>> ListAsync(User user, ListDocumentsQuery query) => (await World.As(user).SendAsync(query)).Ok().Items;

    /// <summary>
    /// Reads the kept texts.
    /// </summary>
    /// <returns>The rows.</returns>
    private async Task<List<DocumentText>> TextsAsync()
    {
        await using var db = World.OpenContext();
        return await db.DocumentTexts.AsNoTracking().ToListAsync(Token);
    }

    /// <summary>
    /// Keeps what the database answered to the commands that failed.
    /// </summary>
    private sealed class FailedCommands : DbCommandInterceptor
    {
        /// <summary>
        /// Gets the messages.
        /// </summary>
        public List<string> Messages { get; } = [];

        /// <inheritdoc />
        public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
        {
            Messages.Add(eventData.Exception.Message);
            return Task.CompletedTask;
        }
    }
}
