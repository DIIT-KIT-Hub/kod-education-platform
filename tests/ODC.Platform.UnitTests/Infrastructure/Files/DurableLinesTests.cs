using System.Globalization;
using ODC.Platform.Infrastructure.Files;

namespace ODC.Platform.UnitTests.Infrastructure.Files;

/// <summary>
/// The files that are only added to — the copies of the audit chains' checkpoints and the record of the erased accounts —:
/// what a crash cut short goes and is told, only the end of a long file is read, and only a file somebody else has open is
/// tried again (reviews R5-D04, R5-D07, R5-C07). The lines of these tests have four characters.
/// </summary>
public sealed class DurableLinesTests : IDisposable
{
    /// <summary>
    /// The result code of Windows for a full disk (<c>ERROR_DISK_FULL</c>).
    /// </summary>
    private const int DiskFull = unchecked((int)0x80070070);

    /// <summary>
    /// The folder of the test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// How many bytes were cut off, each time some were.
    /// </summary>
    private readonly List<int> _cutOff = [];

    /// <summary>
    /// The lines the file was said to hold at the last append.
    /// </summary>
    private IReadOnlyList<string> _held = [];

    /// <summary>
    /// Gets the file.
    /// </summary>
    private string Target => Path.Combine(_folder.Path, "lines", "test.jsonl");

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void A_file_is_created_with_its_folder_and_only_added_to()
    {
        Assert.Equal(1, Append("0001"));
        Assert.Equal(1, Append("0002"));

        Assert.Equal("0001\n0002\n", File.ReadAllText(Target));
        Assert.Equal(["0001"], _held);
        Assert.Empty(_cutOff);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(8)]
    public void An_unfinished_line_is_cut_off_and_told(int? tail)
    {
        Write("0001\n0002\n00");

        Append("0003", tail);

        Assert.Equal("0001\n0002\n0003\n", File.ReadAllText(Target));
        Assert.Equal([2], _cutOff);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(6)]
    public void A_whole_last_line_without_a_line_end_stays_and_nothing_is_told(int? tail)
    {
        Write("0001\n0002");

        Append("0003", tail);

        Assert.Equal("0001\n0002\n0003\n", File.ReadAllText(Target));
        Assert.Contains("0002", _held);
        Assert.Empty(_cutOff);
    }

    [Theory]
    [InlineData(23)]
    [InlineData(22)]
    public void Only_the_whole_lines_at_the_end_of_a_long_file_are_compared(int tail)
    {
        // The part read begins amid a line or right at the beginning of one, whose line is then left out too.
        var before = string.Concat(Enumerable.Range(0, 1000).Select(static i => i.ToString("D4", CultureInfo.InvariantCulture) + "\n"));
        Write(before + "10");

        Append("1000", tail);

        Assert.Equal(before + "1000\n", File.ReadAllText(Target));
        Assert.Equal(["0997", "0998", "0999"], _held.TakeLast(3));
        Assert.InRange(_held.Count, 3, 4);
        Assert.Equal([2], _cutOff);
    }

    [Fact]
    public void An_unfinished_line_longer_than_the_part_read_is_cut_off_whole()
    {
        Write("0001\n" + new string('x', 50));

        Append("0002", tail: 10);

        Assert.Equal("0001\n0002\n", File.ReadAllText(Target));
        Assert.Equal(["0001"], _held);
        Assert.Equal([50], _cutOff);
    }

    [Fact]
    public void Only_a_file_somebody_else_has_open_counts_as_in_use()
    {
        Write("0001\n");
        using (new FileStream(Target, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.True(DurableLines.IsInUse(Assert.Throws<IOException>(OpenTarget)));
        }

        Assert.False(DurableLines.IsInUse(new IOException("The disk is full.", DiskFull)));
        Assert.False(DurableLines.IsInUse(new FileNotFoundException("The file is gone.")));
    }

    [Fact]
    public void A_failure_of_the_disk_is_not_tried_again()
    {
        // Review R5-D07: a hundred attempts held the round for five seconds before it told anything.
        var attempts = 0;

        var failure = Assert.Throws<IOException>(() => DurableLines.WhenFree<int>(() =>
        {
            attempts++;
            throw new IOException("The disk is full.", DiskFull);
        }));

        Assert.Equal((1, DiskFull), (attempts, failure.HResult));
    }

    [Fact]
    public void A_file_in_use_is_tried_again_until_it_is_free()
    {
        Write("0001\n");
        var attempts = 0;
        var holder = new FileStream(Target, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var length = DurableLines.WhenFree(() =>
            {
                if (++attempts == 3)
                {
                    holder.Dispose();
                }

                using var stream = new FileStream(Target, FileMode.Open, FileAccess.Read, FileShare.Read);
                return stream.Length;
            });

            Assert.Equal((3, 5L), (attempts, length));
        }
        finally
        {
            holder.Dispose();
        }
    }

    /// <summary>
    /// Opens the file for reading and closes it.
    /// </summary>
    private void OpenTarget() => new FileStream(Target, FileMode.Open, FileAccess.Read, FileShare.Read).Dispose();

    /// <summary>
    /// Writes the file as something left it.
    /// </summary>
    /// <param name="content">The content.</param>
    private void Write(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Target)!);
        File.WriteAllText(Target, content);
    }

    /// <summary>
    /// Appends a line, noting what the file was said to hold and what was cut off.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="tail">How many bytes at the end of the file are read (null: all of it).</param>
    /// <returns>How many lines were added.</returns>
    private int Append(string line, int? tail = null)
        => DurableLines.Append(
            Target,
            static text => text.Length == 4,
            held =>
            {
                _held = held;
                return [line];
            },
            _cutOff.Add,
            tail);
}
