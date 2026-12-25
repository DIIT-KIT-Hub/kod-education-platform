using System.Globalization;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The arithmetic of retention: counted from the first of January after the year a case was closed in, in Kyiv.
/// </summary>
public sealed class CaseRetentionTests
{
    /// <summary>
    /// A person.
    /// </summary>
    private static readonly Guid Person = Guid.NewGuid();

    [Theory]
    [InlineData(1, "2027-12-31")]
    [InlineData(3, "2029-12-31")]
    [InlineData(75, "2101-12-31")]
    public void The_years_are_counted_from_the_year_after_the_closing(int years, string last)
        => Assert.Equal(DateOnly.ParseExact(last, "yyyy-MM-dd", CultureInfo.InvariantCulture), new CaseRetention(CaseRetentionKind.Years, years).LastDay(2026));

    [Fact]
    public void A_permanent_case_never_expires_and_one_kept_until_needed_does_after_its_year()
    {
        Assert.Null(new CaseRetention(CaseRetentionKind.Permanent, null).LastDay(2026));
        Assert.Equal(new DateOnly(2026, 12, 31), new CaseRetention(CaseRetentionKind.UntilNoLongerNeeded, null).LastDay(2026));
    }

    [Theory]
    [InlineData(CaseRetentionKind.Years, null)]
    [InlineData(CaseRetentionKind.Years, 0)]
    [InlineData(CaseRetentionKind.Years, CaseRetention.MaxYears + 1)]
    [InlineData(CaseRetentionKind.Permanent, 5)]
    [InlineData(CaseRetentionKind.UntilNoLongerNeeded, 5)]
    public void A_retention_that_says_two_things_or_nothing_is_refused(CaseRetentionKind kind, int? years)
        => Assert.Throws<DomainException>(() => new CaseRetention(kind, years).EnsureValid());

    [Fact]
    public void The_year_of_the_closing_is_that_of_Kyiv()
    {
        // 23:30 UTC on 31 December is 01:30 of the new year in Kyiv.
        var caseFile = Case(new CaseRetention(CaseRetentionKind.Years, 1));
        caseFile.Close(Person, new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero));

        Assert.Equal(new DateOnly(2028, 12, 31), caseFile.RetainUntil);
    }

    [Fact]
    public void A_case_expires_only_after_its_last_day_and_only_when_closed()
    {
        var caseFile = Case(new CaseRetention(CaseRetentionKind.Years, 1));
        Assert.False(caseFile.HasExpired(new DateOnly(2100, 1, 1)));

        caseFile.Close(Person, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
        Assert.False(caseFile.HasExpired(new DateOnly(2027, 12, 31)));
        Assert.True(caseFile.HasExpired(new DateOnly(2028, 1, 1)));
    }

    [Fact]
    public void A_closed_permanent_case_never_expires()
    {
        var caseFile = Case(new CaseRetention(CaseRetentionKind.Permanent, null));
        caseFile.Close(Person, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));

        Assert.False(caseFile.HasExpired(new DateOnly(2500, 1, 1)));
    }

    /// <summary>
    /// A case of 2026.
    /// </summary>
    /// <param name="retention">How long it is kept.</param>
    /// <returns>The case.</returns>
    private static CaseFile Case(CaseRetention retention) => new(2026, new CaseFileDetails("01-05", "Накази", Guid.NewGuid(), retention, null, null));
}
