using ODC.Modules.Documents.Counterparties.Commands.DeleteCounterparty;
using ODC.Modules.Documents.Counterparties.Commands.SetCounterpartyStatus;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyDocuments;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Counterparties;

/// <summary>
/// The counterparties of documents: who chooses and who sees them, the filter, the export and the history of a counterparty.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class CounterpartyDocumentTests(PostgresDatabase database) : CounterpartyTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task The_author_names_counterparties_and_a_later_save_replaces_them()
    {
        var first = (await AddAsync(Entity())).Ok();
        var second = (await AddAsync(Entity("АТ «Банк»", OtherEdrpou))).Ok();
        var id = await NamingAsync(submit: false, first, second);
        Assert.Equal(["АТ «Банк»", "ТОВ «Приклад»"], await ShownAsync(Member(World.AuthorA), id));

        Assert.True((await Member(World.AuthorA).SendAsync((await DocumentChange.OfAsync(id, World, BuiltInDocumentTypes.Order)) with { CounterpartyIds = [second] })).IsSuccess);
        Assert.Equal(second, Assert.Single((await Member(World.AuthorA).SendAsync(new GetDocumentForEditQuery(id))).Ok().Counterparties).Id);
        Assert.Equal(["АТ «Банк»"], await ShownAsync(Member(World.AuthorA), id));
    }

    [Fact]
    public async Task An_unknown_an_inactive_and_an_eleventh_counterparty_are_refused_while_a_kept_one_stays()
    {
        var kept = (await AddAsync(Entity())).Ok();
        var id = await NamingAsync(submit: false, kept);
        Assert.True((await Keeper().SendAsync(new SetCounterpartyStatusCommand(kept, false))).IsSuccess);

        Assert.True((await Member(World.AuthorA).SendAsync((await DocumentChange.OfAsync(id, World, BuiltInDocumentTypes.Order)) with { CounterpartyIds = [kept] })).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await Member(World.AuthorA).SendAsync(Create([World.SignerA]) with { CounterpartyIds = [kept] })).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(World.AuthorA).SendAsync(Create([World.SignerA]) with { CounterpartyIds = [Guid.NewGuid()] })).Failure());
        var many = Enumerable.Range(0, DocumentCounterparty.MaxPerDocument + 1).Select(static _ => Guid.NewGuid()).ToList();
        Assert.Equal(ErrorType.Validation, (await Member(World.AuthorA).SendAsync(Create([World.SignerA]) with { CounterpartyIds = many })).Failure());
    }

    [Fact]
    public async Task A_counterparty_of_a_document_is_not_deleted()
    {
        var used = (await AddAsync(Entity())).Ok();
        await NamingAsync(submit: false, used);

        Assert.Equal(CounterpartyDesk.InUseErrorCode, (await Keeper().SendAsync(new DeleteCounterpartyCommand(used))).Error?.Code);
    }

    [Fact]
    public async Task A_participant_sees_the_counterparties_and_a_guest_does_not()
    {
        var counterparty = (await AddAsync(Entity())).Ok();
        var id = (await Member(World.AuthorA).SendAsync(Create([World.SignerA, World.SignerB], submit: true) with { CounterpartyIds = [counterparty] })).Ok();

        Assert.Equal(["ТОВ «Приклад»"], await ShownAsync(Member(World.SignerA), id));
        Assert.Empty(await ShownAsync(Guest(World.SignerB), id));

        // Not even the number of rows an identifier leaves is a guest's to learn.
        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerB).SendAsync(new ListDocumentsQuery { CounterpartyId = counterparty })).Failure());
    }

    [Fact]
    public async Task The_register_and_the_history_show_the_documents_the_person_sees()
    {
        var counterparty = (await AddAsync(Entity())).Ok();
        var sent = await NamingAsync(submit: true, counterparty);
        var draft = await NamingAsync(submit: false, counterparty);
        await RegisterAsync();

        Assert.Equal(new[] { sent, draft }.Order(), (await FindAsync(World.AuthorA, counterparty)).Order());
        Assert.Equal([sent], await FindAsync(World.SignerA, counterparty));
        Assert.Equal(new[] { sent, draft }.Order(), (await HistoryAsync(World.AuthorA, counterparty)).Order());
        Assert.Equal([sent], await HistoryAsync(World.SignerA, counterparty));
        Assert.Empty(await HistoryAsync(World.SignerA2, counterparty));
        Assert.Empty(await HistoryAsync(World.AuthorA, counterparty, archive: true));
        Assert.Equal(ErrorType.NotFound, (await Member(World.AuthorA).SendAsync(new ListCounterpartyDocumentsQuery(Guid.NewGuid(), false, new PageRequest()))).Failure());
    }

    [Fact]
    public async Task What_the_author_changes_while_correcting_is_not_the_signer_s_to_learn()
    {
        var sent = (await AddAsync(Entity())).Ok();
        var secret = (await AddAsync(Entity("Таємний контрагент", OtherEdrpou))).Ok();
        var id = await NamingAsync(submit: true, sent);
        await RefuseAsync(id, World.SignerA);
        Assert.True((await Member(World.AuthorA).SendAsync((await DocumentChange.OfAsync(id, World, BuiltInDocumentTypes.Order)) with { CounterpartyIds = [secret] })).IsSuccess);

        Assert.Equal(["ТОВ «Приклад»"], await ShownAsync(Member(World.SignerA), id));
        Assert.Equal([id], await HistoryAsync(World.SignerA, sent));
        Assert.Empty(await HistoryAsync(World.SignerA, secret));
        Assert.Equal([id], await HistoryAsync(World.AuthorA, secret));

        // The version sent still names the first one, so it stays.
        Assert.Equal(CounterpartyDesk.InUseErrorCode, (await Keeper().SendAsync(new DeleteCounterpartyCommand(sent))).Error?.Code);
    }

    [Fact]
    public async Task The_export_names_the_counterparties()
    {
        var counterparty = (await AddAsync(Entity())).Ok();
        await NamingAsync(submit: true, counterparty);

        var file = (await Member(World.AuditorB).SendAsync(new ExportDocumentsQuery(new ListDocumentsQuery { CounterpartyId = counterparty }, RegisterFormat.Csv))).Ok();
        await using var content = file.Content;
        using var reader = new StreamReader(content);
        var text = await reader.ReadToEndAsync(Token);
        Assert.Contains("\"Контрагенти\"", text, StringComparison.Ordinal);
        Assert.Contains("ТОВ «Приклад»", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The names a card shows.
    /// </summary>
    /// <param name="reader">Who reads.</param>
    /// <param name="id">The document.</param>
    /// <returns>The names.</returns>
    private static async Task<IReadOnlyList<string>> ShownAsync(DocumentWorld.Session reader, Guid id)
        => [.. (await reader.SendAsync(new GetDocumentQuery(id))).Ok().Counterparties.Select(static c => c.Name)];

    /// <summary>
    /// Registers an order for signer A that names counterparties.
    /// </summary>
    /// <param name="submit">Whether to send it.</param>
    /// <param name="counterparties">The counterparties.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> NamingAsync(bool submit, params Guid[] counterparties)
        => (await Member(World.AuthorA).SendAsync(Create([World.SignerA], submit) with { CounterpartyIds = counterparties })).Ok();

    /// <summary>
    /// Finds the documents of a counterparty in the register.
    /// </summary>
    /// <param name="user">Who looks.</param>
    /// <param name="counterparty">The counterparty.</param>
    /// <returns>The documents.</returns>
    private async Task<IReadOnlyList<Guid>> FindAsync(User user, Guid counterparty)
        => [.. (await Member(user).SendAsync(new ListDocumentsQuery { CounterpartyId = counterparty })).Ok().Items.Select(static d => d.Id)];

    /// <summary>
    /// Reads the documents on the card of a counterparty.
    /// </summary>
    /// <param name="user">Who looks.</param>
    /// <param name="counterparty">The counterparty.</param>
    /// <param name="archive">Whether to read the archived ones.</param>
    /// <returns>The documents.</returns>
    private async Task<IReadOnlyList<Guid>> HistoryAsync(User user, Guid counterparty, bool archive = false)
        => [.. (await Member(user).SendAsync(new ListCounterpartyDocumentsQuery(counterparty, archive, new PageRequest()))).Ok().Items.Select(static d => d.Id)];
}
