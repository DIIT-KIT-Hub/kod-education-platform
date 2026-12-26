using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Scanning;

namespace ODC.Platform.UnitTests.Infrastructure.Scanning;

/// <summary>
/// The age of the scanner's signatures: old ones and those of an unknown age are told apart, logged once a day and forgotten
/// once the scanner has new ones.
/// </summary>
public sealed class SignatureAgeTests
{
    /// <summary>
    /// The clock, a day after the signatures of <see cref="Fresh"/> were built.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The scanner.
    /// </summary>
    private readonly ScriptedFileScanner _scanner = new();

    /// <summary>
    /// The log.
    /// </summary>
    private readonly RecordingLogger<SignatureAgeService> _log = new();

    /// <summary>
    /// Gets an answer with a date.
    /// </summary>
    private static ScannerVersion Fresh => ScannerVersion.Parse("ClamAV 1.4.1/27500/Thu Dec 24 09:26:38 2026");

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("ClamAV 1.4.1/27500/Thu Dec 24 09:26:38 2026", 24)]
    [InlineData("ClamAV 0.103.8/26900/Thu Dec  3 09:26:38 2026", 3)]
    public void The_date_of_the_signatures_is_read(string reply, int day)
        => Assert.Equal(new DateTimeOffset(2026, 12, day, 9, 26, 38, TimeSpan.Zero), ScannerVersion.Parse(reply).SignaturesBuiltAt);

    [Theory]
    [InlineData("")]
    [InlineData("ClamAV 1.4.1")]
    [InlineData("ClamAV 1.4.1/27500")]
    [InlineData("ClamAV 1.4.1/27500/")]
    [InlineData("ClamAV 1.4.1/27500/24.12.2026")]
    [InlineData("ClamAV 1.4.1/27500/Thu Dec 24 09:26:38 2026/more")]
    [InlineData("UNKNOWN COMMAND")]
    public void An_answer_without_a_readable_date_is_unknown_and_not_old(string reply)
    {
        var age = Age();
        age.Record(ScannerVersion.Parse(reply));

        Assert.Equal(SignatureProblem.Unknown, age.Problem);
    }

    [Fact]
    public void Signatures_grow_old_by_the_clock_and_a_date_of_the_future_is_no_age()
    {
        var age = Age();
        Assert.Equal(SignatureProblem.None, age.Problem);
        age.Record(Fresh);

        _clock.Advance(TimeSpan.FromDays(6));
        Assert.Equal(SignatureProblem.None, age.Problem);
        _clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(SignatureProblem.Old, age.Problem);

        age.Record(new ScannerVersion("ClamAV", _clock.GetUtcNow().AddDays(2)));
        Assert.Equal(SignatureProblem.Unknown, age.Problem);
    }

    [Fact]
    public void Zero_days_turn_the_check_off()
    {
        var age = Age(days: 0);
        age.Record(ScannerVersion.Parse("ClamAV 1.4.1"));

        Assert.False(age.IsWatched);
        Assert.Equal(SignatureProblem.None, age.Problem);
    }

    [Fact]
    public async Task Old_signatures_are_told_once_a_day_until_there_are_new_ones()
    {
        var age = Age();
        using var service = new SignatureAgeService(_scanner, age, Options.Create(Settings(7)), _clock, _log);

        // Nobody answers yet: asked again soon, and nothing is said of the age.
        Assert.Equal(SignatureAgeService.PeriodOfTrouble, await service.CheckAsync(Token));
        _scanner.Version = Fresh;
        Assert.Equal(SignatureAgeService.Period, await service.CheckAsync(Token));
        Assert.Empty(_log.Messages);

        _clock.Advance(TimeSpan.FromDays(10));
        Assert.Equal(SignatureAgeService.PeriodOfTrouble, await service.CheckAsync(Token));
        await service.CheckAsync(Token);
        Assert.Single(_log.Messages);

        // A scanner that falls silent makes its signatures no younger.
        _scanner.Version = null;
        _clock.Advance(SignatureAgeService.WarningPeriod);
        await service.CheckAsync(Token);
        Assert.Equal(SignatureProblem.Old, age.Problem);
        Assert.Equal(2, _log.Messages.Count);

        _scanner.Version = new ScannerVersion("ClamAV", _clock.GetUtcNow());
        Assert.Equal(SignatureAgeService.Period, await service.CheckAsync(Token));
        Assert.Equal(SignatureProblem.None, age.Problem);
        Assert.Equal(2, _log.Messages.Count);
    }

    /// <summary>
    /// The settings of a configured scanner.
    /// </summary>
    /// <param name="days">How old the signatures may be.</param>
    /// <returns>The settings.</returns>
    private static AntivirusOptions Settings(int days) => new() { Host = "clamd", MaxSignatureAgeDays = days };

    /// <summary>
    /// What is known of the signatures, nothing yet.
    /// </summary>
    /// <param name="days">How old they may be.</param>
    /// <returns>The age.</returns>
    private SignatureAge Age(int days = 7) => new(Options.Create(Settings(days)), _clock);
}
