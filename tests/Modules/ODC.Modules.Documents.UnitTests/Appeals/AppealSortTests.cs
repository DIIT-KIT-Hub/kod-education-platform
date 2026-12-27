using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Queries.SearchAppeals;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.UnitTests.Appeals;

/// <summary>
/// The order of the register of appeals: every column sorts it both ways, and none tells what the reader is not shown.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class AppealSortTests(PostgresDatabase database) : AppealTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The order of identifiers in PostgreSQL: by their bytes as they are written.
    /// </summary>
    private static readonly IComparer<Guid> DatabaseOrder = Comparer<Guid>.Create(static (a, b) => string.CompareOrdinal(a.ToString(), b.ToString()));

    [Fact]
    public async Task Every_column_sorts_the_register_both_ways()
    {
        var road = await TakeAsync(Manager, Received(World.World.A, World.SignerA2) with { Subject = "Б: дорога", ApplicantName = "Яременко Яна" });
        var light = await TakeAsync(Manager, Received(World.World.A) with { Subject = "В: освітлення", ApplicantName = "Андрієнко Алла" });
        var water = await TakeAsync(Manager, Received(World.World.A, World.ReaderA, AppealKind.InformationRequest) with { Subject = "А: вода", ApplicantName = "Коваленко Кіра" });
        Assert.True((await CloseAsync(Manager, road, Today)).IsSuccess);

        Assert.Equal([water, road, light], await IdsAsync(Manager, "subject", false));
        Assert.Equal([light, road, water], await IdsAsync(Manager, "subject", true));
        Assert.Equal([light, water, road], await IdsAsync(Manager, "applicant", false));
        Assert.Equal([road, water, light], await IdsAsync(Manager, "applicant", true));
        Assert.Equal([light, water, road], await IdsAsync(Manager, "state", false));
        Assert.Equal([road, water, light], await IdsAsync(Manager, "state", true));
        Assert.Equal(water, (await IdsAsync(Manager, "due", false))[0]);
        Assert.Equal(water, (await IdsAsync(Manager, "due", true))[^1]);

        // The one given to nobody shows its unit alone and stays last.
        Assert.Equal([road, water, light], await IdsAsync(Manager, "executor", false));
        Assert.Equal([water, road, light], await IdsAsync(Manager, "executor", true));
    }

    [Fact]
    public async Task An_unknown_column_leaves_the_order_of_the_tab()
    {
        var first = await TakeAsync(Manager, Received(World.World.A));
        Pass(TimeSpan.FromHours(1));
        var second = await TakeAsync(Manager, Received(World.World.A, kind: AppealKind.InformationRequest));

        Assert.Equal([second, first], await IdsAsync(Manager, "summary", false));
        Assert.Equal([second, first], await IdsAsync(Manager, null, true));
        Assert.Equal([second, first], await IdsAsync(Manager, "summary", false, AppealListView.InWork));
    }

    [Fact]
    public async Task The_order_by_applicant_tells_nothing_of_a_hidden_name()
    {
        // The unit of the viewer registered these three; another one answers the first two, so their applicants are hidden.
        var hiddenLast = await TakeAsync(ManagerHr, Received(World.World.AHr) with { ResponsibleUnitId = World.World.A.Id, ApplicantName = "Яременко Яна" });
        var hiddenFirst = await TakeAsync(ManagerHr, Received(World.World.AHr) with { ResponsibleUnitId = World.World.A.Id, ApplicantName = "Андрієнко Алла" });
        var shown = await TakeAsync(ManagerHr, Received(World.World.AHr) with { ApplicantName = "Коваленко Кіра" });
        List<Guid> hidden = [.. new[] { hiddenLast, hiddenFirst }.Order(DatabaseOrder)];

        Assert.Equal([shown, .. hidden], await IdsAsync(ViewerHr, "applicant", false));
        Assert.Equal([shown, .. hidden], await IdsAsync(ViewerHr, "applicant", true));
        Assert.Equal([hiddenFirst, shown, hiddenLast], await IdsAsync(ManagerHr, "applicant", false));
        Assert.Equal([hiddenLast, shown, hiddenFirst], await IdsAsync(ManagerHr, "applicant", true));
    }

    [Fact]
    public async Task An_executor_sorts_by_the_names_of_their_own_appeals_and_an_anonymous_one_is_last()
    {
        var last = await TakeAsync(Manager, Received(World.World.A, World.ReaderA) with { ApplicantName = "Яременко Яна" });
        var anonymous = await TakeAsync(Manager, Received(World.World.A) with { IsAnonymous = true });
        var first = await TakeAsync(Manager, Received(World.World.A, World.ReaderA) with { ApplicantName = "Андрієнко Алла" });

        Assert.Equal([first, last], await IdsAsync(World.ReaderA, "applicant", false));
        Assert.Equal([last, first], await IdsAsync(World.ReaderA, "applicant", true));
        Assert.Equal([first, last, anonymous], await IdsAsync(Manager, "applicant", false));
        Assert.Equal([last, first, anonymous], await IdsAsync(Manager, "applicant", true));
    }

    [Fact]
    public async Task Equal_rows_stand_on_one_page_each()
    {
        List<Guid> taken = [];
        for (var number = 0; number < 5; number++)
        {
            taken.Add(await TakeAsync(Manager, Received(World.World.A)));
        }

        foreach (var column in new[] { "subject", "applicant", "state", "due", "executor" })
        {
            List<Guid> read = [];
            for (var page = 1; page <= 3; page++)
            {
                var filter = new AppealSearchRequestDto(AppealListView.All, Page: page, PageSize: 2, SortBy: column);
                read.AddRange((await Member(Manager).SendAsync(new SearchAppealsQuery(filter))).Ok().Items.Select(static a => a.Id));
            }

            Assert.Equivalent(taken, read, strict: true);
        }
    }

    /// <summary>
    /// The appeals of a tab in an order.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="sortBy">The column.</param>
    /// <param name="descending">Whether the greatest comes first.</param>
    /// <param name="view">The tab.</param>
    /// <returns>The appeals.</returns>
    private async Task<List<Guid>> IdsAsync(User reader, string? sortBy, bool descending, AppealListView view = AppealListView.All)
        => [.. (await ListAsync(reader, new AppealSearchRequestDto(view, SortBy: sortBy, Descending: descending))).Select(static a => a.Id)];
}
