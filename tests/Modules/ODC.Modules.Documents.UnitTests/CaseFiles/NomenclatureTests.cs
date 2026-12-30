using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Commands.CloseCaseFile;
using ODC.Modules.Documents.CaseFiles.Commands.CreateCaseFile;
using ODC.Modules.Documents.CaseFiles.Commands.RollOverCaseFiles;
using ODC.Modules.Documents.CaseFiles.Commands.UpdateCaseFile;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Queries.GetCaseFile;
using ODC.Modules.Documents.CaseFiles.Queries.GetCaseInventory;
using ODC.Modules.Documents.CaseFiles.Queries.ListCaseFiles;
using ODC.Modules.Documents.CaseFiles.Queries.ListCaseFileUnits;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The nomenclature of cases: who keeps it, its rules, the new year and who sees what of a case.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class NomenclatureTests(PostgresDatabase database) : CaseFileTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task An_index_is_unique_in_its_year_whatever_the_case()
    {
        _ = await OpenCaseAsync(Details("01-05а"));

        Assert.Equal(CaseFileDesk.IndexTakenCode, (await Member(Keeper).SendAsync(new CreateCaseFileCommand(Year, Details("01-05А")))).Error?.Code);
        Assert.True((await Member(Keeper).SendAsync(new CreateCaseFileCommand(Year + 1, Details("01-05а")))).IsSuccess);
        Assert.Contains(AuditActions.CaseFileCreated, World.Audit.Actions());
    }

    [Fact]
    public async Task Only_whoever_keeps_the_cases_of_the_organization_changes_them()
    {
        var id = await OpenCaseAsync();
        var stranger = World.Person("keeper.b@example.com", "Павленко", "Поліна", World.World.B, KeeperRole);

        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new UpdateCaseFileCommand(id, Details()))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(stranger).SendAsync(new UpdateCaseFileCommand(id, Details()))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(stranger).SendAsync(new GetCaseFileQuery(id))).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(stranger).SendAsync(new CreateCaseFileCommand(Year, Details("09-01")))).Failure());
        Assert.Empty((await Member(stranger).SendAsync(new ListCaseFilesQuery())).Items);
    }

    [Fact]
    public async Task A_case_is_offered_only_the_units_its_keeper_keeps_cases_of()
    {
        var units = (await Member(Keeper).SendAsync(new ListCaseFileUnitsQuery())).Select(static u => u.Id).ToList();

        Assert.Contains(World.World.A.Id, units);
        Assert.DoesNotContain(World.World.B.Id, units);
    }

    [Fact]
    public async Task A_guest_sees_no_case()
    {
        var id = await OpenCaseAsync();

        Assert.Equal(ErrorType.NotFound, (await Guest(World.SignerB).SendAsync(new GetCaseFileQuery(id))).Failure());
        Assert.Empty((await Guest(World.SignerB).SendAsync(new ListCaseFilesQuery())).Items);
    }

    [Fact]
    public async Task A_new_year_takes_the_open_cases_once_and_none_of_their_documents()
    {
        var first = await OpenCaseAsync(Details("01-01"));
        await FileAsync(await SignedAsync(), first);
        _ = await OpenCaseAsync(Details("01-02", CaseRetentionKind.Permanent, null));
        await CloseAsync(await OpenCaseAsync(Details("01-03")));

        var copied = (await Member(Keeper).SendAsync(new RollOverCaseFilesCommand(Year))).Ok();
        Assert.Equal((Year + 1, 2, 0), (copied.Year, copied.Copied, copied.Skipped));
        var again = (await Member(Keeper).SendAsync(new RollOverCaseFilesCommand(Year))).Ok();
        Assert.Equal((0, 2), (again.Copied, again.Skipped));

        var next = (await Member(Keeper).SendAsync(new ListCaseFilesQuery { Year = Year + 1 })).Items;
        Assert.Equal(["01-01", "01-02"], next.Select(static c => c.Index));
        Assert.All(next, static c => Assert.Equal((CaseFileState.Open, 0), (c.State, c.DocumentCount)));
        Assert.Equal(CaseRetentionKind.Permanent, next[1].RetentionKind);
    }

    [Fact]
    public async Task The_cases_are_sorted_by_every_column()
    {
        var journal = await OpenCaseAsync(Details("01-01", years: 3) with { Title = "Журнали" });
        await FileAsync(await SignedAsync(), journal);
        await CloseAsync(await OpenCaseAsync(Details("01-02", CaseRetentionKind.Permanent, null) with { Title = "Акти" }));
        await CloseAsync(await OpenCaseAsync(Details("01-03") with { Title = "Листування" }));

        Assert.Equal(["01-02", "01-01", "01-03"], await SortedAsync("title"));
        Assert.Equal(["01-03", "01-01", "01-02"], await SortedAsync("title", descending: true));
        Assert.Equal(["01-03", "01-02", "01-01"], await SortedAsync("index", descending: true));
        Assert.Equal(["01-03", "01-01", "01-02"], await SortedAsync("retention"));
        Assert.Equal(["01-02", "01-01", "01-03"], await SortedAsync("retention", descending: true));
        Assert.Equal(["01-02", "01-03", "01-01"], await SortedAsync("documents"));
        Assert.Equal(["01-01", "01-02", "01-03"], await SortedAsync("documents", descending: true));
        Assert.Equal(["01-01", "01-02", "01-03"], await SortedAsync("state"));
        Assert.Equal(["01-02", "01-03", "01-01"], await SortedAsync("state", descending: true));

        // The cases kept for ever and those still open have no last day: they stand last both ways.
        Assert.Equal(["01-03", "01-01", "01-02"], await SortedAsync("until"));
        Assert.Equal(["01-03", "01-01", "01-02"], await SortedAsync("until", descending: true));

        Assert.True((await Member(Keeper).SendAsync(new CreateCaseFileCommand(Year + 1, Details("02-01")))).IsSuccess);
        Assert.Equal(["01-01", "01-02", "01-03", "02-01"], await SortedAsync("year"));
        Assert.Equal(["02-01", "01-01", "01-02", "01-03"], await SortedAsync("year", descending: true));
        Assert.Equal(["02-01", "01-01", "01-02", "01-03"], await SortedAsync("nothing of the kind"));
    }

    [Fact]
    public async Task A_closed_case_is_changed_no_more()
    {
        var id = await OpenCaseAsync();
        await CloseAsync(id);

        Assert.Equal(ErrorType.Validation, (await Member(Keeper).SendAsync(new UpdateCaseFileCommand(id, Details(years: 5)))).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(Keeper).SendAsync(new CloseCaseFileCommand(id))).Failure());
        Assert.Equal(new DateOnly(Year + 1, 12, 31), (await CaseAsync(id)).RetainUntil);
    }

    [Fact]
    public async Task The_inventory_shows_the_title_only_of_a_document_the_person_sees()
    {
        var id = await OpenCaseAsync();
        var document = await SignedAsync();
        await FileAsync(document, id);
        var narrow = World.Person("narrow.a@example.com", "Руденко", "Роман", World.World.A, AddRole("narrow-keeper", Permissions.Documents.View, Permissions.Documents.KeepCaseFiles));

        var seen = Assert.Single((await Member(Keeper).SendAsync(new GetCaseInventoryQuery(id, new PageRequest()))).Ok().Items);
        Assert.Equal((document, "Наказ про відпустки"), (seen.DocumentId, seen.Title));

        var hidden = Assert.Single((await Member(narrow).SendAsync(new GetCaseInventoryQuery(id, new PageRequest()))).Ok().Items);
        Assert.Null(hidden.DocumentId);
        Assert.Null(hidden.Title);
        Assert.Equal(seen.RegistrationNumber, hidden.RegistrationNumber);

        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new GetCaseInventoryQuery(id, new PageRequest()))).Failure());
    }

    [Fact]
    public async Task Cases_added_at_the_same_moment_never_pass_the_limit_of_a_year_together()
    {
        await FillAsync(Enumerable.Range(1, CaseFile.MaxPerYear - 1).Select(i => new CaseFile(Year, Details($"10-{i}"))));

        var results = await SendAtOnceAsync(Keeper, i => new CreateCaseFileCommand(Year, Details($"20-{i}")));

        AssertOneFits(results, CreateCaseFileHandler.LimitCode);
        Assert.Equal(CaseFile.MaxPerYear, await World.Db.Set<CaseFile>().CountAsync(static c => c.Year == Year, Token));
    }

    [Fact]
    public async Task A_new_year_and_a_new_case_at_the_same_moment_never_pass_the_limit_together()
    {
        await FillAsync([new CaseFile(Year, Details("01-01"))]);
        await FillAsync(Enumerable.Range(1, CaseFile.MaxPerYear - 1).Select(i => new CaseFile(Year + 1, Details($"10-{i}"))));
        await using var first = World.OpenContext();
        await using var second = World.OpenContext();
        var rolling = World.As(Keeper, first);
        var adding = World.As(Keeper, second);

        var rolled = rolling.SendAsync(new RollOverCaseFilesCommand(Year));
        var added = adding.SendAsync(new CreateCaseFileCommand(Year + 1, Details("20-1")));
        Error?[] errors = [(await rolled).Error, (await added).Error];

        Assert.Equal(CreateCaseFileHandler.LimitCode, Assert.Single(errors, static e => e is not null)!.Code);
        Assert.Equal(CaseFile.MaxPerYear, await World.Db.Set<CaseFile>().CountAsync(static c => c.Year == Year + 1, Token));
    }

    [Fact]
    public async Task An_unfinished_document_without_a_number_is_named_only_to_whoever_sees_it()
    {
        // Review R2-E05: whoever keeps a case need not see every document in it.
        var id = await OpenCaseAsync();
        var document = await SignedAsync();
        await FileAsync(document, id);
        _ = await Dated.Documents.Where(d => d.Id == document).ExecuteUpdateAsync(
            static s => s.SetProperty(static d => d.RegistrationNumber, (string?)null).SetProperty(static d => d.Title, "Таємна назва").SetProperty(static d => d.Status, DocumentStatus.InSigning),
            Token);
        var archivist = World.Person("archivist.a@example.com", "Архипенко", "Анна", World.World.A, AddRole("case-archivist", Permissions.Documents.View, Permissions.Documents.KeepCaseFiles));

        var blind = (await Member(archivist).SendAsync(new CloseCaseFileCommand(id))).Error;
        Assert.Equal(CaseFileDesk.UnfinishedCode, blind?.Code);
        Assert.DoesNotContain("Таємна назва", blind!.Message, StringComparison.Ordinal);
        Assert.Contains("без номера", blind.Message, StringComparison.Ordinal);
        Assert.Contains("Таємна назва", (await Member(Keeper).SendAsync(new CloseCaseFileCommand(id))).Error!.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The indexes of the cases in an order.
    /// </summary>
    /// <param name="key">The sort key.</param>
    /// <param name="descending">Whether the greatest comes first.</param>
    /// <returns>The indexes.</returns>
    private async Task<List<string>> SortedAsync(string key, bool descending = false)
        => [.. (await Member(Keeper).SendAsync(new ListCaseFilesQuery { SortBy = key, Descending = descending })).Items.Select(static c => c.Index)];
}
