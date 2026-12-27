using ODC.Modules.Documents.Counterparties.Commands.CreateCounterparty;
using ODC.Modules.Documents.Counterparties.Commands.DeleteCounterparty;
using ODC.Modules.Documents.Counterparties.Commands.ImportCounterparties;
using ODC.Modules.Documents.Counterparties.Commands.SetCounterpartyStatus;
using ODC.Modules.Documents.Counterparties.Commands.UpdateCounterparty;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Queries.ExportCounterparties;
using ODC.Modules.Documents.Counterparties.Queries.GetCounterparty;
using ODC.Modules.Documents.Counterparties.Queries.ListCounterparties;
using ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyContacts;
using ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyOptions;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Counterparties;

/// <summary>
/// The directory of counterparties: who keeps and who reads it, what is refused, and what of a code a reader is shown.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class CounterpartyDirectoryTests(PostgresDatabase database) : CounterpartyTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// A contact with an address.
    /// </summary>
    private static readonly CounterpartyContactData Accountant = new("Коваль Олена", "Бухгалтер", "olena@example.com", "+380501234567", null);

    [Fact]
    public async Task A_counterparty_is_added_changed_switched_off_and_deleted_and_every_step_is_audited()
    {
        var id = (await AddAsync(Entity(contacts: [Accountant]))).Ok();
        var card = (await Keeper().SendAsync(new GetCounterpartyQuery(id))).Ok();
        Assert.Equal((Edrpou, true, true, true), (card.Code, card.IsActive, card.CanManage, card.CanDelete));
        Assert.Equal("olena@example.com", Assert.Single(card.Contacts).Email);

        Assert.True((await Keeper().SendAsync(new UpdateCounterpartyCommand(id, Entity("ТОВ «Інша назва»") with { Address = "Київ", ShortName = "Інша" }))).IsSuccess);
        card = (await Keeper().SendAsync(new GetCounterpartyQuery(id))).Ok();
        Assert.Equal(("ТОВ «Інша назва»", "Інша", "Київ"), (card.Name, card.ShortName, card.Address));
        Assert.Empty(card.Contacts);

        Assert.True((await Keeper().SendAsync(new SetCounterpartyStatusCommand(id, false))).IsSuccess);
        Assert.True((await Keeper().SendAsync(new SetCounterpartyStatusCommand(id, true))).IsSuccess);
        Assert.True((await Keeper().SendAsync(new DeleteCounterpartyCommand(id))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await Keeper().SendAsync(new GetCounterpartyQuery(id))).Failure());
        Assert.Equal(
            [AuditActions.CounterpartyCreated, AuditActions.CounterpartyUpdated, AuditActions.CounterpartyDeactivated, AuditActions.CounterpartyActivated, AuditActions.CounterpartyDeleted],
            World.Audit.Actions().Where(static a => a.StartsWith("counterparties.", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Only_the_permission_keeps_the_directory()
    {
        var id = (await AddAsync(Entity())).Ok();
        var author = Member(World.AuthorA);
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new CreateCounterpartyCommand(Entity(code: OtherEdrpou)))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new UpdateCounterpartyCommand(id, Entity()))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new SetCounterpartyStatusCommand(id, false))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new DeleteCounterpartyCommand(id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new ExportCounterpartiesQuery(null, null, null))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new ImportCounterpartiesCommand(Upload("list.xlsx"), true))).Failure());
        var card = (await author.SendAsync(new GetCounterpartyQuery(id))).Ok();
        Assert.Equal((false, false), (card.CanManage, card.CanDelete));
    }

    [Fact]
    public async Task Whoever_creates_no_documents_and_a_guest_read_nothing_of_it()
    {
        var id = (await AddAsync(Entity())).Ok();
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new GetCounterpartyQuery(id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerB).SendAsync(new GetCounterpartyQuery(id))).Failure());
    }

    [Fact]
    public async Task A_taxpayer_number_is_whole_only_for_whoever_keeps_the_directory()
    {
        var number = TestTaxNumbers.Next();
        var masked = $"******{number[^4..]}";
        var id = (await AddAsync(new CounterpartyData(CounterpartyKind.Entrepreneur, "Мельник Андрій", null, number, null, null, []))).Ok();

        Assert.Equal(number, (await Keeper().SendAsync(new GetCounterpartyQuery(id))).Ok().Code);
        Assert.Equal(number, Assert.Single((await Keeper().SendAsync(new ListCounterpartiesQuery())).Items).Code);
        Assert.Equal(masked, (await Member(World.AuthorA).SendAsync(new GetCounterpartyQuery(id))).Ok().Code);
        Assert.Equal(masked, Assert.Single((await Member(World.AuthorA).SendAsync(new ListCounterpartiesQuery())).Items).Code);
        Assert.Equal(masked, Assert.Single(await Member(World.AuthorA).SendAsync(new ListCounterpartyOptionsQuery("мельник"))).Code);

        // A part of the number finds nobody, and the audit entry does not name it.
        Assert.Empty((await Member(World.AuthorA).SendAsync(new ListCounterpartiesQuery { Search = number[..5] })).Items);
        Assert.DoesNotContain(World.Audit.Entries, e => e.Details?.Contains(number, StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task A_code_is_taken_once()
    {
        (await AddAsync(Entity())).Ok();
        var other = (await AddAsync(Entity("Інше товариство", OtherEdrpou))).Ok();

        Assert.Equal(CounterpartyDesk.CodeTakenErrorCode, (await AddAsync(Entity("Те саме"))).Error?.Code);
        Assert.Equal(CounterpartyDesk.CodeTakenErrorCode, (await Keeper().SendAsync(new UpdateCounterpartyCommand(other, Entity("Інше товариство")))).Error?.Code);
        Assert.Equal(ErrorType.Validation, (await AddAsync(Entity(code: "14360571"))).Failure());
    }

    [Fact]
    public async Task Of_two_requests_adding_one_code_at_once_one_is_refused()
    {
        await using var first = World.OpenContext();
        await using var second = World.OpenContext();
        var results = await Task.WhenAll(
            World.As(World.RegistrarA, first).SendAsync(new CreateCounterpartyCommand(Entity("Перша"))),
            World.As(World.RegistrarA, second).SendAsync(new CreateCounterpartyCommand(Entity("Друга"))));

        Assert.Single(results, static r => r.IsSuccess);
        Assert.Equal(CounterpartyDesk.CodeTakenErrorCode, Assert.Single(results, static r => !r.IsSuccess).Error?.Code);
    }

    [Fact]
    public async Task A_missing_counterparty_is_not_found()
    {
        var id = Guid.NewGuid();
        Assert.Equal(ErrorType.NotFound, (await Keeper().SendAsync(new UpdateCounterpartyCommand(id, Entity()))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Keeper().SendAsync(new SetCounterpartyStatusCommand(id, false))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Keeper().SendAsync(new DeleteCounterpartyCommand(id))).Failure());
    }

    [Fact]
    public async Task The_list_is_found_by_a_name_and_the_public_code_and_narrowed_by_the_filters()
    {
        var entity = (await AddAsync(Entity() with { ShortName = "Зразок" })).Ok();
        var person = (await AddAsync(new CounterpartyData(CounterpartyKind.Individual, "Коваль 100%", null, null, null, null, []))).Ok();
        Assert.True((await Keeper().SendAsync(new SetCounterpartyStatusCommand(person, false))).IsSuccess);

        Assert.Equal([entity], await FindAsync(new ListCounterpartiesQuery { Search = "зразок" }));
        Assert.Equal([entity], await FindAsync(new ListCounterpartiesQuery { Search = Edrpou[2..6] }));
        Assert.Equal([person], await FindAsync(new ListCounterpartiesQuery { Search = "%" }));
        Assert.Equal([person], await FindAsync(new ListCounterpartiesQuery { Kind = CounterpartyKind.Individual }));
        Assert.Equal([entity], await FindAsync(new ListCounterpartiesQuery { IsActive = true }));
        Assert.Equal([person], await FindAsync(new ListCounterpartiesQuery { IsActive = false }));
        Assert.Equal(entity, Assert.Single(await Member(World.AuthorA).SendAsync(new ListCounterpartyOptionsQuery(null))).Id);
    }

    [Fact]
    public async Task The_list_is_sorted_by_every_column_and_by_the_code_only_for_its_keeper()
    {
        var individual = (await AddAsync(new CounterpartyData(CounterpartyKind.Individual, "Авдієнко Андрій", null, null, null, null, []))).Ok();
        var greater = (await AddAsync(Entity("Банк", OtherEdrpou, Accountant))).Ok();
        var lesser = (await AddAsync(Entity("Водоканал"))).Ok();

        Assert.Equal([individual, greater, lesser], await SortedAsync(Keeper(), "name"));
        Assert.Equal([lesser, greater, individual], await SortedAsync(Keeper(), "name", descending: true));
        Assert.Equal([greater, lesser, individual], await SortedAsync(Keeper(), "kind"));
        Assert.Equal([individual, greater, lesser], await SortedAsync(Keeper(), "kind", descending: true));
        Assert.Equal([individual, lesser, greater], await SortedAsync(Keeper(), "contacts"));
        Assert.Equal([greater, individual, lesser], await SortedAsync(Keeper(), "contacts", descending: true));

        // One without a code stands last both ways.
        Assert.Equal([lesser, greater, individual], await SortedAsync(Keeper(), "code"));
        Assert.Equal([greater, lesser, individual], await SortedAsync(Keeper(), "code", descending: true));

        // An author sees the taxpayer numbers masked, so the order does not tell of them: it stays that of the names.
        Assert.Equal([individual, greater, lesser], await SortedAsync(Member(World.AuthorA), "code"));
    }

    [Fact]
    public async Task Contacts_with_an_address_are_found_only_of_active_counterparties()
    {
        var id = (await AddAsync(Entity(contacts: [Accountant, new CounterpartyContactData("Без адреси", null, null, null, null)]))).Ok();

        Assert.Equal("olena@example.com", Assert.Single(await Member(World.AuthorA).SendAsync(new ListCounterpartyContactsQuery("приклад"))).Email);
        Assert.Equal(id, Assert.Single(await Member(World.AuthorA).SendAsync(new ListCounterpartyContactsQuery("коваль"))).CounterpartyId);
        Assert.Empty(await Member(World.AuthorA).SendAsync(new ListCounterpartyContactsQuery("хтось")));

        Assert.True((await Keeper().SendAsync(new SetCounterpartyStatusCommand(id, false))).IsSuccess);
        Assert.Empty(await Member(World.AuthorA).SendAsync(new ListCounterpartyContactsQuery(null)));
    }

    /// <summary>
    /// The counterparties in an order.
    /// </summary>
    /// <param name="session">Who reads.</param>
    /// <param name="key">The sort key.</param>
    /// <param name="descending">Whether the greatest comes first.</param>
    /// <returns>The counterparties.</returns>
    private static async Task<IReadOnlyList<Guid>> SortedAsync(DocumentWorld.Session session, string key, bool descending = false)
        => [.. (await session.SendAsync(new ListCounterpartiesQuery { SortBy = key, Descending = descending })).Items.Select(static c => c.Id)];

    /// <summary>
    /// Finds counterparties as an author.
    /// </summary>
    /// <param name="query">The filters.</param>
    /// <returns>The counterparties.</returns>
    private async Task<IReadOnlyList<Guid>> FindAsync(ListCounterpartiesQuery query)
        => [.. (await Member(World.AuthorA).SendAsync(query)).Items.Select(static c => c.Id)];
}
