using System.Globalization;
using ODC.Platform.Infrastructure.Reporting;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Infrastructure.Reporting;

/// <summary>
/// What a file tells about its filters, and how many rows it takes.
/// </summary>
public sealed class ReportFactListTests
{
    [Fact]
    public void Only_the_filters_that_were_chosen_leave_a_fact()
    {
        var facts = new ReportFactList()
            .Add("Статус", null)
            .Add("Вид", " ")
            .Add("Автор", "Автор Анна")
            .AddFlag("Прострочені", null)
            .AddFlag("Архів", false)
            .AddFlag("Контроль", true)
            .AddPeriod("Створено", null, null)
            .AddSearch(" ")
            .Items;

        Assert.Equal([new ReportFact("Автор", "Автор Анна"), new ReportFact("Контроль", "Так")], facts);
    }

    [Fact]
    public void A_search_is_told_without_the_searched_text()
        => Assert.Equal([new ReportFact("Пошук", "Так")], new ReportFactList().AddSearch("1234567899").Items);

    [Theory]
    [InlineData("2026-10-01", "2026-10-31", "з 01.10.2026 до 31.10.2026")]
    [InlineData("2026-10-01", null, "з 01.10.2026")]
    [InlineData(null, "2026-10-31", "до 31.10.2026")]
    public void A_period_is_told_in_words(string? from, string? to, string expected)
        => Assert.Equal(expected, Assert.Single(new ReportFactList().AddPeriod("Створено", DayOf(from), DayOf(to)).Items).Value);

    [Fact]
    public void A_moment_is_told_in_kyiv_time()
    {
        var moment = new DateTimeOffset(2026, 10, 20, 21, 30, 0, TimeSpan.Zero);

        Assert.Equal(("21.10.2026, 00:30", "21.10.2026"), (ReportValues.Moment(moment), ReportValues.Day(moment)));
    }

    [Theory]
    [InlineData(17, "17 Б")]
    [InlineData(1536, "1,5 КБ")]
    [InlineData(5 * 1024 * 1024, "5 МБ")]
    public void A_size_is_told_as_the_pages_tell_it(long bytes, string expected) => Assert.Equal(expected, ReportValues.Size(bytes));

    [Fact]
    public void A_person_waits_for_fewer_rows_than_a_job_takes()
    {
        var limits = new ReportLimits();
        Assert.Equal((ReportLimits.InstantRows, ReportLimits.InstantRows, ReportRowLimits.InstantPdfRows), (limits.RowsOf(ReportFormat.Xlsx), limits.RowsOf(ReportFormat.Csv), limits.RowsOf(ReportFormat.Pdf)));

        limits.UseBackground();

        Assert.All(Enum.GetValues<ReportFormat>(), format => Assert.Equal(ReportLimits.BackgroundRows, limits.RowsOf(format)));
    }

    [Fact]
    public void A_refusal_names_the_limit_and_the_code_a_job_is_made_by()
    {
        var error = ReportRowLimits.TooLarge(2_000);

        Assert.Equal((ErrorType.Validation, ReportLimits.TooLargeCode), (error.Type, error.Code));
        Assert.Contains("2000", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Reads a day.
    /// </summary>
    /// <param name="text">The day, year first.</param>
    /// <returns>The day, or <see langword="null"/> without one.</returns>
    private static DateOnly? DayOf(string? text) => text is null ? null : DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
