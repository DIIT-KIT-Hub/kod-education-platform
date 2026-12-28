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
    /// The result code of Windows for a file another process has open in a way that excludes this one
    /// (<c>ERROR_SHARING_VIOLATION</c>).
    /// </summary>
    private const int SharingViolation = unchecked((int)0x80070020);

    /// <summary>
    /// The result code of Windows for a part of a file another process has locked (<c>ERROR_LOCK_VIOLATION</c>).
    /// </summary>
    private const int LockViolation = unchecked((int)0x80070021);

    /// <summary>
    /// The error number of Linux for a lock another process holds (<c>EAGAIN</c>, the same as <c>EWOULDBLOCK</c>).
    /// </summary>
    private const int WouldBlockOnLinux = 11;

    /// <summary>
    /// The error number of macOS and the BSD systems for a lock another process holds (<c>EAGAIN</c>).
    /// </summary>
    private const int WouldBlockOnBsd = 35;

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
    /// <param name="missing">The lines to add, given those the file holds (with <paramref name="tail"/>, its last ones).</param>
    /// <param name="cutOff">Told how many bytes of an unfinished line were cut off the end of the file (review R5-D04: the
    /// caller logs it, since a fragment that goes without a word is also how a line somebody damaged would go).</param>
    /// <param name="tail">How many bytes at the end of the file are read (review R5-C07: a file of years was read whole for
    /// every line added): the caller's lines are compared with the whole lines among them only. None: all of it.</param>
    /// <returns>How many lines were added.</returns>
    public static int Append(string file, Func<string, bool> reads, Func<IReadOnlyList<string>, IReadOnlyList<string>> missing, Action<int>? cutOff = null, int? tail = null)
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
            added = AppendTo(stream, reads, missing, cutOff, tail);
        }

        if (created)
        {
            DurableMoves.Sync(folder);
        }

        return added;
    }

    /// <summary>
    /// Does something with a file, again after a pause while another server (or another command) has it open — and only
    /// then (review R5-D07): a failure of the disk or of the file system is no busy file, and trying it a hundred times
    /// held the round that met it for five seconds before it told anything.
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
            catch (IOException exception) when (attempt < BusyAttempts && IsInUse(exception))
            {
                Thread.Sleep(BusyPause);
            }
        }
    }

    /// <summary>
    /// Whether a failure says that somebody else has the file open: the sharing or lock violation of Windows, on Unix the
    /// lock of the file another process holds (the runtime reports the system's error number: <c>EAGAIN</c>, which is
    /// <c>EWOULDBLOCK</c>). A missing file or folder, a full or failing disk and every other failure are not.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns>The result.</returns>
    internal static bool IsInUse(IOException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        // The failures with a class of their own (a missing file or folder, a path too long, the end of a stream) are none.
        if (exception.GetType() != typeof(IOException))
        {
            return false;
        }

        if (OperatingSystem.IsWindows())
        {
            return exception.HResult is SharingViolation or LockViolation;
        }

        return exception.HResult is WouldBlockOnLinux or WouldBlockOnBsd;
    }

    /// <summary>
    /// Appends lines to an open file.
    /// </summary>
    /// <param name="stream">The file, open for this server alone.</param>
    /// <param name="reads">Whether a text is one whole line.</param>
    /// <param name="missing">The lines to add, given those the file holds.</param>
    /// <param name="cutOff">Told how many bytes of an unfinished line were cut off.</param>
    /// <param name="tail">How many bytes at the end of the file are read (null: all of it).</param>
    /// <returns>How many lines were added.</returns>
    private static int AppendTo(FileStream stream, Func<string, bool> reads, Func<IReadOnlyList<string>, IReadOnlyList<string>> missing, Action<int>? cutOff, int? tail)
    {
        var (start, content) = ReadLastLines(stream, tail);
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
                stream.SetLength(start + end);
                cutOff?.Invoke(content.Length - end);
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

    /// <summary>
    /// Reads the end of an open file from the beginning of a line on.
    /// </summary>
    /// <param name="stream">The file.</param>
    /// <param name="tail">How many bytes of it at most (null: the whole file, as when its end holds no line end).</param>
    /// <returns>Where the part begins in the file, and its content.</returns>
    private static (long Start, byte[] Content) ReadLastLines(FileStream stream, int? tail)
    {
        if (tail is { } bytes && stream.Length > bytes)
        {
            var start = stream.Length - bytes;
            var part = ReadFrom(stream, start);

            // It begins amid a line: the first line of which nothing is missing begins after the first line end.
            var first = part.AsSpan().IndexOf((byte)'\n') + 1;
            if (first > 0)
            {
                return (start + first, part[first..]);
            }
        }

        return (0, ReadFrom(stream, 0));
    }

    /// <summary>
    /// Reads an open file from a place to its end.
    /// </summary>
    /// <param name="stream">The file.</param>
    /// <param name="start">The place.</param>
    /// <returns>The content.</returns>
    private static byte[] ReadFrom(FileStream stream, long start)
    {
        var content = new byte[stream.Length - start];
        stream.Seek(start, SeekOrigin.Begin);
        stream.ReadExactly(content);
        return content;
    }
}
