using System.Text;
using ODC.Modules.Documents.Counterparties.Commands.CreateCounterparty;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Queries.ExportContracts;
using ODC.Modules.Documents.Documents.Contracts.Queries.GetContractTotals;
using ODC.Modules.Documents.Documents.Contracts.Queries.ListContracts;
using ODC.Modules.Documents.Documents.Contracts.Queries.SearchContractPeople;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Home.Queries.GetDashboard;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.UnitTests.Contracts;

/// <summary>
/// The register of contracts: a contract nobody showed the reader adds neither a row nor an amount; the filters, the totals,
/// the export and the figure of the home page.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class ContractRegisterTests(PostgresDatabase database) : ContractTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task Rows_and_totals_hold_only_the_contracts_the_reader_sees()
    {
        var kept = await ContractAsync(Terms with { ResponsibleId = World.SignerS.Id, Amount = 100m });
        var other = await ContractAsync(Terms with { Amount = 50.25m });
        var euro = await ContractAsync(Terms with { Amount = 7m, Currency = "EUR" });

        Assert.Equal([kept, other, euro], await FindAsync(World.RegistrarA, new ListContractsQuery { SortBy = "amount", Descending = true }));
        Assert.Equal([("UAH", 150.25m, 2), ("EUR", 7m, 1)], await TotalsAsync(World.RegistrarA));
        Assert.Equal([kept], await FindAsync(World.SignerS, new ListContractsQuery()));
        Assert.Equal([("UAH", 100m, 1)], await TotalsAsync(World.SignerS));
        Assert.Empty(await FindAsync(World.ReaderA, new ListContractsQuery()));
        Assert.Empty(await TotalsAsync(World.ReaderA));
        Assert.False((await Guest(World.SignerB).SendAsync(new ListContractsQuery())).IsSuccess);
        Assert.False((await Guest(World.SignerB).SendAsync(new GetContractTotalsQuery(new ListContractsQuery()))).IsSuccess);
    }

    [Fact]
    public async Task The_filters_leave_the_contracts_that_answer_them()
    {
        var soon = await ContractAsync(Terms with { EndsOn = new DateOnly(2026, 11, 10), Amount = 10m, ResponsibleId = World.ReaderA.Id });
        var late = await ContractAsync(Terms with { EndsOn = new DateOnly(2026, 10, 1), Amount = 20m, UnitId = World.World.AHr.Id });
        var free = await ContractAsync(Terms with { EndsOn = null, Amount = 30m, Currency = "USD", Subject = "Оренда приміщення" });
        var prolonged = await ContractAsync(Terms with
        {
            EndsOn = new DateOnly(2026, 12, 20),
            Prolongation = ContractProlongation.Automatic,
            ProlongationMonths = 12,
            NoticeDays = 30,
            Amount = null,
        });
        var draft = await DraftAsync();
        Assert.True((await SetAsync(World.AuthorA, draft, Terms)).IsSuccess);

        Assert.Equal([late, soon, prolonged, draft, free], await FindAsync(World.AuthorA, new ListContractsQuery { SortBy = "end" }));
        Assert.Equal([soon, prolonged], await FindAsync(World.AuthorA, new ListContractsQuery { State = ContractState.Expiring }));
        Assert.Equal([late], await FindAsync(World.AuthorA, new ListContractsQuery { State = ContractState.Expired }));
        Assert.Equal([free], await FindAsync(World.AuthorA, new ListContractsQuery { State = ContractState.Active }));
        Assert.Equal([draft], await FindAsync(World.AuthorA, new ListContractsQuery { State = ContractState.Draft }));
        Assert.Equal([soon], await FindAsync(World.AuthorA, new ListContractsQuery { EndsWithin = 30 }));
        Assert.Equal([soon], await FindAsync(World.AuthorA, new ListContractsQuery { ResponsibleId = World.ReaderA.Id }));
        Assert.Equal([late], await FindAsync(World.AuthorA, new ListContractsQuery { AmountFrom = 15m, AmountTo = 25m }));
        Assert.Equal([free], await FindAsync(World.AuthorA, new ListContractsQuery { Currency = "usd" }));
        Assert.Equal([free], await FindAsync(World.AuthorA, new ListContractsQuery { Search = "оренда" }));
        Assert.Equal(5, (await FindAsync(World.AuthorA, new ListContractsQuery { UnitId = World.World.AHr.Id })).Count);
        Assert.Empty(await FindAsync(World.AuthorA, new ListContractsQuery { UnitId = World.World.SDev.Id }));

        Assert.Equal(1, (await Member(World.ReaderA).SendAsync(new GetDashboardQuery())).ExpiringContracts);
        Assert.Equal(0, (await Member(World.AuthorA).SendAsync(new GetDashboardQuery())).ExpiringContracts);
    }

    [Fact]
    public async Task The_register_is_sorted_by_the_subject_the_responsible_person_and_the_state()
    {
        var soon = await ContractAsync(Terms with { EndsOn = new DateOnly(2026, 11, 10), Subject = "Оренда", ResponsibleId = World.ReaderA.Id });
        var late = await ContractAsync(Terms with { EndsOn = new DateOnly(2026, 10, 1), Subject = "Аудит", ResponsibleId = World.SignerS.Id });
        var free = await ContractAsync(Terms with { EndsOn = null, Subject = "Ремонт" });
        var draft = await DraftAsync();
        Assert.True((await SetAsync(World.AuthorA, draft, Terms with { Subject = "Охорона" })).IsSuccess);

        Assert.Equal([late, soon, draft, free], await SortedAsync("contract"));
        Assert.Equal([free, draft, soon, late], await SortedAsync("contract", descending: true));

        // In the order of a contract's life: a draft, in force, ending soon, expired.
        Assert.Equal([draft, free, soon, late], await SortedAsync("state"));
        Assert.Equal([late, soon, free, draft], await SortedAsync("state", descending: true));

        // Nobody responsible stands last both ways.
        Assert.Equal([late, soon], (await SortedAsync("responsible"))[..2]);
        Assert.Equal([soon, late], (await SortedAsync("responsible", descending: true))[..2]);
    }

    [Fact]
    public async Task The_order_of_the_states_is_that_of_the_badges()
    {
        _ = await ContractAsync(Terms with { EndsOn = new DateOnly(2026, 12, 20), Prolongation = ContractProlongation.Automatic, ProlongationMonths = 12, NoticeDays = 30 });
        _ = await ContractAsync(Terms with { EndsOn = new DateOnly(2027, 12, 20), Prolongation = ContractProlongation.Automatic, ProlongationMonths = 12, NoticeDays = 30 });
        _ = await ContractAsync(Terms with { EndsOn = new DateOnly(2026, 10, 1) });
        _ = await ContractAsync(Terms with { EndsOn = new DateOnly(2026, 11, 10) });
        Assert.True((await SetAsync(World.AuthorA, await DraftAsync(), Terms)).IsSuccess);

        var shown = (await Member(World.AuthorA).SendAsync(new ListContractsQuery { SortBy = "state" })).Ok().Items.Select(static c => c.State);

        Assert.Equal([ContractState.Draft, ContractState.Active, ContractState.Expiring, ContractState.Expiring, ContractState.Expired], shown);
    }

    [Fact]
    public async Task A_contract_with_several_counterparties_goes_by_the_first_name_and_one_without_any_last()
    {
        var alpha = await PartyAsync("Альфа", "14360570");
        var beta = await PartyAsync("Бета", "37193071");
        var none = await NamingAsync();
        var second = await NamingAsync(beta);
        var both = await NamingAsync(beta, alpha);

        Assert.Equal([both, second, none], await SortedAsync("counterparties"));
        Assert.Equal([second, both, none], await SortedAsync("counterparties", descending: true));
    }

    [Fact]
    public async Task An_export_holds_the_visible_contracts_and_is_audited()
    {
        await ContractAsync(Terms with { ResponsibleId = World.SignerS.Id, Subject = "Видимий предмет" });
        await ContractAsync(Terms with { Subject = "Прихований предмет" });

        var file = (await Member(World.SignerS).SendAsync(new ExportContractsQuery(new ListContractsQuery { Search = "предмет" }, RegisterFormat.Csv))).Ok();

        using var reader = new StreamReader(file.Content, Encoding.UTF8);
        var text = await reader.ReadToEndAsync(Token);
        Assert.Contains("Видимий предмет", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Прихований", text, StringComparison.Ordinal);
        var entry = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.ContractsExported);
        Assert.DoesNotContain("предмет", entry.Details!, StringComparison.Ordinal);
        Assert.False((await Guest(World.SignerB).SendAsync(new ExportContractsQuery(new ListContractsQuery(), RegisterFormat.Csv))).IsSuccess);
    }

    [Fact]
    public async Task Only_people_who_open_documents_are_offered_as_responsible()
    {
        Assert.Equal(World.ReaderA.Id, Assert.Single(await Member(World.AuthorA).SendAsync(new SearchContractPeopleQuery("Іваненко"))).Id);
        Assert.Empty(await Member(World.AuthorA).SendAsync(new SearchContractPeopleQuery("Коваль")));
    }

    /// <summary>
    /// The documents of the first page.
    /// </summary>
    /// <param name="user">Who reads.</param>
    /// <param name="query">The filters.</param>
    /// <returns>The identifiers.</returns>
    private async Task<List<Guid>> FindAsync(User user, ListContractsQuery query)
        => [.. (await Member(user).SendAsync(query)).Ok().Items.Select(static c => c.DocumentId)];

    /// <summary>
    /// The contracts author A sees in an order.
    /// </summary>
    /// <param name="key">The sort key.</param>
    /// <param name="descending">Whether the greatest comes first.</param>
    /// <returns>The documents.</returns>
    private Task<List<Guid>> SortedAsync(string key, bool descending = false)
        => FindAsync(World.AuthorA, new ListContractsQuery { SortBy = key, Descending = descending });

    /// <summary>
    /// Adds a legal entity to the directory.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="code">The code.</param>
    /// <returns>The counterparty.</returns>
    private async Task<Guid> PartyAsync(string name, string code)
        => (await Member(World.RegistrarA).SendAsync(new CreateCounterpartyCommand(new CounterpartyData(CounterpartyKind.LegalEntity, name, null, code, null, null, [])))).Ok();

    /// <summary>
    /// Registers a draft of a contract with its terms that names counterparties.
    /// </summary>
    /// <param name="parties">The counterparties.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> NamingAsync(params Guid[] parties)
    {
        var stage = RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve));
        var command = new CreateDocumentCommand("Договір", null, BuiltInDocumentTypes.Contract, World.World.AHr.Id, [stage], Cades, false, Upload()) { CounterpartyIds = parties };
        var id = (await Member(World.AuthorA).SendAsync(command)).Ok();
        Assert.True((await SetAsync(World.AuthorA, id, Terms)).IsSuccess);
        return id;
    }

    /// <summary>
    /// The totals of the whole register.
    /// </summary>
    /// <param name="user">Who reads.</param>
    /// <returns>The totals.</returns>
    private async Task<List<(string Currency, decimal Amount, int Count)>> TotalsAsync(User user)
        => [.. (await Member(user).SendAsync(new GetContractTotalsQuery(new ListContractsQuery()))).Ok().Select(static t => (t.Currency, t.Amount, t.Count))];
}
