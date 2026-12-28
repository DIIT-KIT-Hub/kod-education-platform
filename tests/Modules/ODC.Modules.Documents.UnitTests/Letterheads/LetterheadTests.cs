using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Composition.Commands.ComposeDocument;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Commands.AddDocumentLink;
using ODC.Modules.Documents.Documents.Links.Commands.RemoveDocumentLink;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.DocumentTypes.Queries.ListManagedDocumentTypes;
using ODC.Modules.Documents.Letterheads.Commands.CreateLetterhead;
using ODC.Modules.Documents.Letterheads.Commands.DeleteLetterhead;
using ODC.Modules.Documents.Letterheads.Commands.UpdateLetterhead;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Modules.Documents.Letterheads.Queries.ListLetterheads;
using ODC.Modules.Documents.Letterheads.Queries.PreviewLetterhead;
using ODC.Modules.Documents.Letterheads.Services;
using ODC.Modules.Documents.UnitTests.Registration;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Letterheads;

/// <summary>
/// The letterheads of an organization: who keeps them, which a type may print on, and what the documents written in the
/// cabinet show.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class LetterheadTests(PostgresDatabase database) : RegistrationTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// A letterhead of letters.
    /// </summary>
    private static readonly LetterheadContent ForLetters = new(LetterheadKind.Letter, LetterheadLayout.Cornered, null, null, null, true, null, null, "вул. Садова, 1", null, null, null);

    /// <summary>
    /// Everything a type may print.
    /// </summary>
    private static readonly LetterheadRequisites Everything = new(null, null, true, true, true, true, true, true);

    [Fact]
    public async Task A_letterhead_is_added_changed_and_deleted_and_every_step_is_audited()
    {
        var id = await AddAsync("Листи");

        Assert.True((await Keeper().SendAsync(new UpdateLetterheadCommand(id, "Листи установи", false, ForLetters with { ShortName = "НО" }))).IsSuccess);
        var letterhead = Assert.Single(await Keeper().SendAsync(new ListLetterheadsQuery()));
        Assert.Equal(("Листи установи", false, "НО"), (letterhead.Name, letterhead.IsActive, letterhead.ShortName));
        Assert.Empty(letterhead.TypeNames);

        Assert.True((await Keeper().SendAsync(new DeleteLetterheadCommand(id))).IsSuccess);
        Assert.Empty(await Keeper().SendAsync(new ListLetterheadsQuery()));
        Assert.Equal(
            [AuditActions.LetterheadCreated, AuditActions.LetterheadUpdated, AuditActions.LetterheadDeleted],
            World.Audit.Actions().Where(static a => a.StartsWith("documents.letterhead-", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Only_whoever_keeps_the_types_keeps_the_letterheads()
    {
        var id = await AddAsync("Листи");
        var author = Member(World.AuthorA);

        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new CreateLetterheadCommand("Інший", ForLetters))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new UpdateLetterheadCommand(id, "Інший", true, ForLetters))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new DeleteLetterheadCommand(id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new PreviewLetterheadQuery(ForLetters))).Failure());
    }

    [Fact]
    public async Task A_name_taken_and_an_unknown_letterhead_are_refused()
    {
        await AddAsync("Листи");

        Assert.Equal(LetterheadService.TakenErrorCode, (await Keeper().SendAsync(new CreateLetterheadCommand("ЛИСТИ", ForLetters))).Error?.Code);
        Assert.Equal(ErrorType.NotFound, (await Keeper().SendAsync(new UpdateLetterheadCommand(Guid.CreateVersion7(), "Інший", true, ForLetters))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Keeper().SendAsync(new DeleteLetterheadCommand(Guid.CreateVersion7()))).Failure());
    }

    [Fact]
    public async Task One_too_many_is_refused()
    {
        World.Db.AddRange(Enumerable.Range(1, Letterhead.MaxLetterheads).Select(static n => new Letterhead($"Бланк {n}", ForLetters)));
        await World.Db.SaveChangesAsync(Token);

        Assert.Equal(LetterheadService.LimitErrorCode, (await Keeper().SendAsync(new CreateLetterheadCommand("Зайвий", ForLetters))).Error?.Code);
    }

    [Fact]
    public async Task One_a_type_prints_on_is_made_inactive_and_stays_with_that_type_only()
    {
        var id = await AddAsync("Листи");
        Assert.True((await ChooseAsync(BuiltInDocumentTypes.Letter, id)).IsSuccess);

        Assert.Equal(LetterheadService.InUseErrorCode, (await Keeper().SendAsync(new DeleteLetterheadCommand(id))).Error?.Code);
        Assert.Single(Assert.Single(await Keeper().SendAsync(new ListLetterheadsQuery())).TypeNames);
        Assert.True((await Keeper().SendAsync(new UpdateLetterheadCommand(id, "Листи", false, ForLetters))).IsSuccess);

        Assert.True((await ChooseAsync(BuiltInDocumentTypes.Letter, id)).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await ChooseAsync(BuiltInDocumentTypes.Memo, id)).Failure());
        Assert.Equal(ErrorType.Validation, (await ChooseAsync(BuiltInDocumentTypes.Memo, Guid.CreateVersion7())).Failure());
        var type = (await Keeper().SendAsync(new ListManagedDocumentTypesQuery())).Single(static t => t.Id == BuiltInDocumentTypes.Letter);
        Assert.Equal((id, true), (type.Letterhead!.LetterheadId, type.Letterhead.HasReference));
    }

    [Fact]
    public async Task The_sample_shows_what_is_typed_and_keeps_nothing()
    {
        var pdf = (await Keeper().SendAsync(new PreviewLetterheadQuery(ForLetters with { FullName = "Нова назва" }))).Ok();

        Assert.Contains(PlacedTexts.Read(pdf), static t => t.Text.Trim() == "Нова назва");
        Assert.False(await World.Db.Set<Letterhead>().AnyAsync(Token));
        Assert.Equal(ErrorType.Validation, (await Keeper().SendAsync(new PreviewLetterheadQuery(ForLetters with { FullName = new string('а', 301) }))).Failure());
    }

    [Fact]
    public async Task A_written_letter_prints_what_the_cabinet_knows()
    {
        Assert.True((await ChooseAsync(BuiltInDocumentTypes.Letter, await AddAsync("Листи"))).IsSuccess);
        var received = await ReceiveAsync("45/7");
        var id = await WriteAsync();
        var blank = await TextsAsync(id);
        Assert.Contains($"{World.SignerA.FirstName} {World.SignerA.LastName.ToUpperInvariant()}", blank);
        Assert.Contains($"{World.RegistrarA.LastName} {World.RegistrarA.FirstName}", blank);
        Assert.Contains("вул. Садова, 1", blank);
        Assert.DoesNotContain(blank, static t => t.Contains("45/7", StringComparison.Ordinal));

        var link = (await Keeper().SendAsync(new AddDocumentLinkCommand(id, received, DocumentLinkKind.AnswerTo))).Ok();
        Assert.True((await FindAsync(id)).AwaitsFile);
        Assert.Contains("На № 45/7 від 19.10.2026", await TextsAsync(id));

        Assert.True((await Keeper().SendAsync(new RemoveDocumentLinkCommand(id, link))).IsSuccess);
        Assert.True((await FindAsync(id)).AwaitsFile);
    }

    [Fact]
    public async Task Another_kind_of_link_and_a_type_without_a_letterhead_ask_for_no_new_file()
    {
        var received = await ReceiveAsync("45/7");
        var id = await WriteAsync();
        await TextsAsync(id);

        (await Keeper().SendAsync(new AddDocumentLinkCommand(id, received, DocumentLinkKind.AnswerTo))).Ok();
        Assert.False((await FindAsync(id)).AwaitsFile);

        Assert.True((await ChooseAsync(BuiltInDocumentTypes.Letter, await AddAsync("Листи"))).IsSuccess);
        (await Keeper().SendAsync(new AddDocumentLinkCommand(id, received, DocumentLinkKind.Related))).Ok();
        Assert.False((await FindAsync(id)).AwaitsFile);
    }

    [Fact]
    public async Task A_file_made_before_stays_until_its_author_makes_it_anew()
    {
        var letterhead = await AddAsync("Листи");
        Assert.True((await ChooseAsync(BuiltInDocumentTypes.Letter, letterhead)).IsSuccess);
        var id = await WriteAsync();
        await TextsAsync(id);
        var key = (await FindAsync(id)).File.StorageKey;

        Assert.True((await Keeper().SendAsync(new UpdateLetterheadCommand(letterhead, "Листи", true, ForLetters with { FullName = "Нова назва" }))).IsSuccess);
        Assert.Equal((false, key), ((await FindAsync(id)).AwaitsFile, (await FindAsync(id)).File.StorageKey));

        Assert.True((await Keeper().SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Про постачання", null, BuiltInDocumentTypes.Letter, World.World.A.Id, RouteOf.Sequence(World.SignerA.Id), Cades, false, null))).IsSuccess);
        Assert.Contains("Нова назва", await TextsAsync(id));
        Assert.NotEqual(key, (await FindAsync(id)).File.StorageKey);
    }

    [Fact]
    public async Task Letterheads_added_at_the_same_moment_never_pass_the_limit_together()
    {
        await FillAsync(Enumerable.Range(1, Letterhead.MaxLetterheads - 1).Select(static i => new Letterhead($"Бланк {i}", ForLetters)));

        var results = await SendAtOnceAsync(World.RegistrarA, static i => new CreateLetterheadCommand($"Новий бланк {i}", ForLetters));

        AssertOneFits(results, LetterheadService.LimitErrorCode);
        Assert.Equal(Letterhead.MaxLetterheads, await World.Db.Set<Letterhead>().CountAsync(Token));
    }

    /// <summary>
    /// Whoever keeps the types, who writes the letters here too.
    /// </summary>
    /// <returns>Their session.</returns>
    private DocumentWorld.Session Keeper() => Member(World.RegistrarA);

    /// <summary>
    /// Adds a letterhead of letters.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The letterhead.</returns>
    private async Task<Guid> AddAsync(string name) => (await Keeper().SendAsync(new CreateLetterheadCommand(name, ForLetters))).Ok();

    /// <summary>
    /// Chooses the letterhead of a built-in type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="letterhead">The letterhead.</param>
    /// <returns>The result.</returns>
    private Task<Result> ChooseAsync(Guid type, Guid letterhead)
        => Keeper().SendAsync(new UpdateDocumentTypeCommand(
            type, "Вид", new DocumentTypeSettings(null, 10, true, null, false, null, [], LetterheadId: letterhead, LetterheadRequisites: Everything)));

    /// <summary>
    /// Registers a draft of a letter written in the cabinet.
    /// </summary>
    /// <returns>The document.</returns>
    private async Task<Guid> WriteAsync()
        => (await Keeper().SendAsync(Create([World.SignerA], unit: World.World.A.Id, title: "Про постачання") with
        {
            DocumentTypeId = BuiltInDocumentTypes.Letter,
            File = null,
            Source = new DocumentSource(null, "<p>Повідомляємо про згоду.</p>"),
        })).Ok();

    /// <summary>
    /// Makes the file of a letter and reads its texts.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The texts.</returns>
    private async Task<List<string>> TextsAsync(Guid id)
    {
        (await Keeper().SendAsync(new ComposeDocumentCommand(id))).Ok();
        return PlacedTexts.Read(World.Files.Stored[(await FindAsync(id)).File.StorageKey]).ConvertAll(static t => t.Text.Trim());
    }

    /// <summary>
    /// Reads a document as the database holds it.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The document as it is stored.</returns>
    private Task<Document> FindAsync(Guid id) => World.Db.Set<Document>().AsNoTracking().SingleAsync(d => d.Id == id, Token);
}
