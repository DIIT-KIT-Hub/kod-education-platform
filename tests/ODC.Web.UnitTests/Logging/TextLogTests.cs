using ODC.Web.Logging;
using Serilog;

namespace ODC.Web.UnitTests.Logging;

/// <summary>
/// The text file of the log: an entry stays on its line whatever a request sent (audit WEB-03), and the file of a day that
/// reached its size goes on in another one instead of losing the entries (audit RATE-06).
/// </summary>
public sealed class TextLogTests : IDisposable
{
    /// <summary>
    /// Values with a line break and with a control sequence.
    /// </summary>
    private static readonly string[] Values = ["a\r\u2028b", "\u001b[31m\u202Ec"];

    /// <summary>
    /// The folder of the log.
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("odc-log-").FullName;

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void A_value_with_line_breaks_begins_no_entry_of_its_own()
    {
        Write(new LoggingOptions(), static logger =>
        {
            logger.Information("GET {RequestPath} by {UserAgent}", "/x\n2026-12-22 10:00:00.000 +02:00 [INF] forged", (object)Values);
            logger.Error(new InvalidOperationException("first\n2026-12-22 10:00:00.000 +02:00 [INF] forged"), "It failed");
        });

        var lines = File.ReadAllLines(Assert.Single(Directory.GetFiles(_folder)));
        Assert.Contains(@"/x\n2026-12-22", lines[0], StringComparison.Ordinal);

        // A list is written as JSON, which escapes the backslash once more.
        Assert.Contains(@"a\\r\\u2028b", lines[0], StringComparison.Ordinal);
        Assert.Contains(@"\\u001b[31m\\u202ec", lines[0], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("It failed", lines[1], StringComparison.Ordinal);
        Assert.All(lines[2..].Where(static line => line.Length > 0), static line => Assert.StartsWith("    ", line, StringComparison.Ordinal));
        Assert.Contains(lines, static line => line.StartsWith("    2026-12-22", StringComparison.Ordinal));
    }

    [Fact]
    public void A_full_file_is_followed_by_another_one_of_the_same_day()
    {
        var filler = new string('x', 100_000);
        Write(new LoggingOptions { MaxFileMegabytes = 1 }, logger =>
        {
            for (var i = 0; i < 15; i++)
            {
                logger.Information("{Filler}", filler);
            }

            logger.Information("The last entry");
        });

        var files = Directory.GetFiles(_folder);
        Assert.True(files.Length > 1, "One file only.");
        Assert.Contains(files, static file => File.ReadAllText(file).Contains("The last entry", StringComparison.Ordinal));
    }

    [Fact]
    public void No_more_files_are_kept_than_the_settings_say()
    {
        var filler = new string('x', 600_000);
        Write(new LoggingOptions { MaxFileMegabytes = 1, RetainedFiles = 2 }, logger =>
        {
            for (var i = 0; i < 12; i++)
            {
                logger.Information("{Filler}", filler);
            }
        });

        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }

    /// <summary>
    /// Writes entries into the file of the log.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <param name="write">Writes the entries.</param>
    private void Write(LoggingOptions options, Action<ILogger> write)
    {
        var configuration = new LoggerConfiguration();
        LoggingExtensions.AddFile(configuration, options, Path.Combine(_folder, "odc-.log"));
        using var logger = configuration.CreateLogger();
        write(logger);
    }
}
