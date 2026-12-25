using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.DocumentTypes;

/// <summary>
/// The registration numbers on PostgreSQL: a type that counts on its own, one that shares the organization's counter, a
/// new year, numbers taken before and registrations at the same moment.
/// </summary>
public sealed class DocumentNumberTests : DocumentCardTestBase, IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentNumberTests"/> class with the numbers of production.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public DocumentNumberTests(PostgresDatabase database)
        : base(database)
        => World.RealNumbers = true;

    [Fact]
    public async Task A_type_with_its_own_numbers_counts_from_one_every_kyiv_year()
    {
        await NumberAsync(BuiltInDocumentTypes.Order, "Н-{yyyy}/{n}", own: true);

        Assert.Equal("Н-2026/000001", await RegisterNumberAsync());
        Assert.Equal("Н-2026/000002", await RegisterNumberAsync());

        // Half an hour after midnight in Kyiv the UTC year is still the old one.
        World.Clock.Now = new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero);
        Assert.Equal("Н-2027/000001", await RegisterNumberAsync());
    }

    [Fact]
    public async Task The_other_types_share_the_organization_s_counter()
    {
        var first = await RegisterNumberAsync();
        await NumberAsync(BuiltInDocumentTypes.Memo, "{code}-{yy}-{n}/{unit}", own: false);
        var second = await RegisterNumberAsync(BuiltInDocumentTypes.Memo);

        Assert.StartsWith("2026/", first, StringComparison.Ordinal);
        Assert.StartsWith("Memo-26-", second, StringComparison.Ordinal);
        Assert.EndsWith($"/{World.World.AHr.Code}", second, StringComparison.Ordinal);
        Assert.Equal(CounterOf(first[5..]) + 1, CounterOf(second["Memo-26-".Length..].Split('/')[0]));
    }

    [Fact]
    public async Task A_refused_document_leaves_no_gap_in_the_numbers_of_its_type()
    {
        await NumberAsync(BuiltInDocumentTypes.Order, "Н-{yyyy}/{n}", own: true);
        Assert.Equal("Н-2026/000001", await RegisterNumberAsync());

        // Nobody on the route: the domain refuses to send it.
        Assert.Equal(ErrorType.Validation, (await Member(World.AuthorA).SendAsync(Create([], submit: true))).Failure());
        Assert.Equal("Н-2026/000002", await RegisterNumberAsync());
    }

    [Fact]
    public async Task A_type_that_begins_to_count_on_its_own_passes_over_the_numbers_already_given()
    {
        await NumberAsync(BuiltInDocumentTypes.Order, "Н-{yyyy}/{n}", own: false);
        var last = "Н-2026/000000";
        for (var i = 0; i < 3; i++)
        {
            last = await RegisterNumberAsync();
        }

        // The counter of the type starts below them, wherever the shared one stood.
        await NumberAsync(BuiltInDocumentTypes.Order, "Н-{yyyy}/{n}", own: true);
        _ = await Dated.Database.ExecuteSqlAsync($"INSERT INTO document_type_counters (type_id, year, last_number) VALUES ({BuiltInDocumentTypes.Order}, 2026, {CounterOf(last[7..]) - 1})", Token);

        Assert.Equal(CounterOf(last[7..]) + 1, CounterOf((await RegisterNumberAsync())[7..]));
    }

    [Fact]
    public async Task Registrations_at_the_same_moment_get_numbers_of_their_own_without_gaps()
    {
        await NumberAsync(BuiltInDocumentTypes.Order, "Н-{yyyy}/{n}", own: true);
        var contexts = Enumerable.Range(0, 8).Select(_ => World.OpenContext()).ToList();
        try
        {
            var sessions = contexts.ConvertAll(context => World.As(World.AuthorA, context));
            var results = await Task.WhenAll(sessions.Select(session => session.SendAsync(Create([World.SignerA]))));

            Assert.All(results, static r => Assert.True(r.IsSuccess, r.Error?.Message));
            var numbers = await Dated.Documents.AsNoTracking().Select(static d => d.RegistrationNumber).Order().ToListAsync(Token);
            Assert.Equal(Enumerable.Range(1, 8).Select(static n => $"Н-2026/{n:D6}"), numbers);
        }
        finally
        {
            foreach (var context in contexts)
            {
                await context.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task A_number_of_a_rolled_back_registration_is_given_again()
    {
        await NumberAsync(BuiltInDocumentTypes.Order, "Н-{yyyy}/{n}", own: true);
        Dated.ChangeTracker.Clear();
        var type = await Dated.DocumentTypes.AsNoTracking().SingleAsync(static t => t.Id == BuiltInDocumentTypes.Order, Token);
        var numbers = new DocumentNumberGenerator(Dated, World.Clock);
        await using (await Dated.Database.BeginTransactionAsync(Token))
        {
            Assert.Equal("Н-2026/000001", await numbers.GetNextAsync(type, "HR", Token));
        }

        Assert.Equal("Н-2026/000001", await ModelRules.InTransactionAsync(Dated, ct => numbers.GetNextAsync(type, "HR", ct), Token));
    }

    /// <summary>
    /// The value of a written counter.
    /// </summary>
    /// <param name="digits">The digits.</param>
    /// <returns>The number.</returns>
    private static long CounterOf(string digits) => long.Parse(digits, CultureInfo.InvariantCulture);

    /// <summary>
    /// Sets the numbering of a built-in type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="template">The template.</param>
    /// <param name="own">Whether it counts on its own.</param>
    /// <returns>A task.</returns>
    private async Task NumberAsync(Guid type, string template, bool own)
    {
        var saved = await Member(World.RegistrarA).SendAsync(new UpdateDocumentTypeCommand(type, "Вид", new DocumentTypeSettings(null, 10, true, template, own, null, [])));
        Assert.True(saved.IsSuccess, saved.Error?.Message);
    }

    /// <summary>
    /// Registers a draft of a type and reads its number.
    /// </summary>
    /// <param name="type">The type (an order when not given).</param>
    /// <returns>The number.</returns>
    private async Task<string> RegisterNumberAsync(Guid? type = null)
    {
        var id = (await Member(World.AuthorA).SendAsync(Create([World.SignerA]) with { DocumentTypeId = type ?? BuiltInDocumentTypes.Order })).Ok();
        return (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok().RegistrationNumber ?? string.Empty;
    }
}
