using System.Text;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// A file of lines that is only added to and written to the disk at once: the copies of the audit chains' checkpoints and the
/// record of the erased accounts. Several servers and commands may use one; a line a crash cut short is no line.
/// </summary>
internal static class DurableLines
{
    /// <summary>
    /// How often a file another server is writing is tried again, with <see cref="BusyPause"/> in between.
    /// </summary>
    private const int BusyAttempts = 100;

    /// <summary>
    /// The pause before a file another server is writing is tried again.
    /// </summary>
    private static readonly TimeSpan BusyPause = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// Reads a file: its lines and, last, what follows the last line end (empty in a whole file).
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The lines.</returns>
    public static string[] Read(string file) => WhenFree(() => File.ReadAllText(file, Encoding.UTF8)).Split('\n');

    /// <summary>
    /// Appends lines after the last whole one and writes them to the disk. What a crash cut short at the end of the file is
    /// cut off first (review R5-C01): given a line end of its own it would become a damaged line in the middle.
    /// </summary>
    /// <param name="file">The file (created with its folder when missing).</param>
    /// <param name="reads">Whether a text is one whole line: decides about an end without a line end.</param>
    /// <param name="missing">The lines to add, given those the file holds.</param>
    /// <returns>How many lines were added.</returns>
    public static int Append(string file, Func<string, bool> reads, Func<IReadOnlyList<string>, IReadOnlyList<string>> missing)
    {
        ArgumentNullException.ThrowIfNull(reads);
        ArgumentNullException.ThrowIfNull(missing);
        var folder = Path.GetDirectoryName(Path.GetFullPath(file))!;
        DurableMoves.CreatePrivateFolder(folder);
        var created = !File.Exists(file);
        int added;

        // Nobody else has the file open meanwhile: an unfinished line is a crash's, never another server's write under way.
        using (var stream = WhenFree(() => new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)))
        {
            added = AppendTo(stream, reads, missing);
        }

        if (created)
        {
            DurableMoves.Sync(folder);
        }

        return added;
    }

    /// <summary>
    /// Does something with a file, again after a pause while another server (or another command) has it open.
    /// </summary>
    /// <typeparam name="T">What the work returns.</typeparam>
    /// <param name="work">The work.</param>
    /// <returns>Its result.</returns>
    public static T WhenFree<T>(Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return work();
            }
            catch (IOException exception) when (attempt < BusyAttempts && exception is not (FileNotFoundException or DirectoryNotFoundException))
            {
                Thread.Sleep(BusyPause);
            }
        }
    }

    /// <summary>
    /// Appends lines to an open file.
    /// </summary>
    /// <param name="stream">The file, open for this server alone.</param>
    /// <param name="reads">Whether a text is one whole line.</param>
    /// <param name="missing">The lines to add, given those the file holds.</param>
    /// <returns>How many lines were added.</returns>
    private static int AppendTo(FileStream stream, Func<string, bool> reads, Func<IReadOnlyList<string>, IReadOnlyList<string>> missing)
    {
        var content = new byte[stream.Length];
        stream.ReadExactly(content);
        var end = content.AsSpan().LastIndexOf((byte)'\n') + 1;
        var text = new StringBuilder();
        if (end < content.Length)
        {
            if (reads(Encoding.UTF8.GetString(content.AsSpan(end))))
            {
                // Whole but for its line end: a line the reading counts, so it stays.
                end = content.Length;
                text.Append('\n');
            }
            else
            {
                stream.SetLength(end);
            }
        }

        var added = missing(Encoding.UTF8.GetString(content.AsSpan(0, end)).Split('\n', StringSplitOptions.RemoveEmptyEntries));
        foreach (var line in added)
        {
            text.Append(line).Append('\n');
        }

        stream.Seek(0, SeekOrigin.End);
        stream.Write(Encoding.UTF8.GetBytes(text.ToString()));
        stream.Flush(flushToDisk: true);
        return added.Count;
    }
}
