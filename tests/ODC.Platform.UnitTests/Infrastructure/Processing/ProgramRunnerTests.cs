using ODC.Processing.Core.Conversion;
using ODC.Processing.Core.Programs;

namespace ODC.Platform.UnitTests.Infrastructure.Processing;

/// <summary>
/// What is kept of what a program that opens somebody else's file writes: never more than was asked for (review R8-E06).
/// </summary>
public sealed class ProgramRunnerTests : IDisposable
{
    /// <summary>
    /// The folder of the runs.
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("odc-programs-").FullName;

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task A_line_without_an_end_is_read_by_parts_and_only_its_end_is_kept()
    {
        var line = new string('x', 300_000) + "Pages: 7";
        await File.WriteAllTextAsync(Path.Combine(_folder, "said.txt"), line, TestContext.Current.CancellationToken);

        var outcome = await RunAsync("said.txt", 1000);

        Assert.Equal(ConversionVerdict.Done, outcome.Verdict);
        Assert.Equal(line[^1000..], outcome.Output);
    }

    [Fact]
    public async Task The_lines_of_an_output_end_alike_and_nothing_is_kept_unasked()
    {
        await File.WriteAllTextAsync(Path.Combine(_folder, "said.txt"), "eng\r\nukr\n", TestContext.Current.CancellationToken);

        Assert.Equal("eng\nukr\n", (await RunAsync("said.txt", 1000)).Output);
        Assert.Equal(string.Empty, (await RunAsync("said.txt", 0)).Output);
    }

    [Fact]
    public async Task Of_what_a_failed_program_says_the_beginning_is_kept()
    {
        var outcome = await RunAsync("missing.txt", 1000);

        Assert.Equal(ConversionVerdict.EndedWithError, outcome.Verdict);
        Assert.InRange(outcome.Said.Length, 1, 500);
    }

    [Fact]
    public async Task A_child_that_outlives_the_program_does_not_hold_the_run_beyond_its_time_r4_f02()
    {
        // Review R4-F02: the end of the output was awaited without the limit, and the child keeps the pipe open.
        var limit = TimeSpan.FromSeconds(3);
        var call = OperatingSystem.IsWindows()
            ? new ProgramCall(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/d", "/c", "start", "/b", "ping", "-n", "25", "127.0.0.1"], Path.GetTempPath(), limit)
            : new ProgramCall("/bin/sh", ["-c", "sleep 25 & echo done"], Path.GetTempPath(), limit);

        var outcome = await ProgramRunner.RunAsync(call, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);

        Assert.Equal(ConversionVerdict.TimedOut, outcome.Verdict);
    }

    /// <summary>
    /// Prints a file of the folder with a program every system has.
    /// </summary>
    /// <param name="file">The name of the file.</param>
    /// <param name="kept">How much of the output is kept.</param>
    /// <returns>The outcome.</returns>
    private Task<ConversionOutcome> RunAsync(string file, int kept)
    {
        var call = OperatingSystem.IsWindows()
            ? new ProgramCall(Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/d", "/c", "type", file], _folder, TimeSpan.FromSeconds(30))
            : new ProgramCall("/bin/cat", [file], _folder, TimeSpan.FromSeconds(30));
        return ProgramRunner.RunAsync(call with { KeptOutput = kept }, TestContext.Current.CancellationToken);
    }
}
