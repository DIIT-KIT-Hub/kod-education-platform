using System.Globalization;
using System.Text;
using System.Text.Json;
using ODC.Platform.Infrastructure.Files;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// The copies of the chains' checkpoints outside the databases (the anchors): one JSON line per checkpoint, appended and
/// written to the disk, in a file per trail and key (<c>{trail}-{key}.jsonl</c>) in <c>Organizations:BackupRoot/audit/chain</c>.
/// Whoever rewrites a database can neither remove a checkpoint from it nor change one without the copy showing it
/// (<see cref="AuditChain.VerifyAsync"/>). The folder belongs on storage the database's administrators cannot write
/// (another server, write-once storage, the backups): docs/DEPLOYMENT.md. Every checkpoint is also logged.
/// </summary>
/// <param name="folder">The folder of the files.</param>
/// <param name="logger">The logger (null: nothing is logged).</param>
public sealed partial class AuditAnchors(string folder, ILogger<AuditAnchors>? logger = null)
{
    /// <summary>
    /// The end of the name of a file of anchors.
    /// </summary>
    private const string Extension = ".jsonl";

    /// <summary>
    /// How much of the end of a file is compared before new checkpoints are appended (review R5-C07): some two hundred
    /// lines, far more than several servers write there between a reading and the writing that follows it.
    /// </summary>
    private const int ComparedBytes = 64 * 1024;

    /// <summary>
    /// Gets the folder of the files.
    /// </summary>
    public string Folder { get; } = folder;

    /// <summary>
    /// The folder of the anchors under the folder of the audit archives.
    /// </summary>
    /// <param name="archives">The folder of the audit archives (<c>Organizations:BackupRoot/audit</c>).</param>
    /// <returns>The folder.</returns>
    public static string FolderUnder(string archives) => Path.Combine(archives, "chain");

    /// <summary>
    /// The line of a checkpoint.
    /// </summary>
    /// <param name="checkpoint">The checkpoint.</param>
    /// <returns>The JSON object, on one line.</returns>
    public static string Format(AuditCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("id", checkpoint.Id);
            writer.WriteString("kind", checkpoint.Kind.ToString());
            writer.WriteNumber("sequence", checkpoint.Sequence);
            writer.WriteString("hash", Convert.ToHexStringLower(checkpoint.Hash));
            writer.WriteString("createdAt", checkpoint.CreatedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            writer.WriteString("keyId", checkpoint.KeyId);
            writer.WriteString("seal", Convert.ToHexStringLower(checkpoint.Seal));
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>
    /// Reads the anchors of a trail under a key: every one from the operator's last acceptance on (what came before it
    /// was accepted as it is), whether files of other keys exist for the trail, and whether any exists at all.
    /// </summary>
    /// <param name="trail">The trail (<see cref="AuditChain.TrailOf"/>).</param>
    /// <param name="keyId">The key's fingerprint.</param>
    /// <param name="until">Leaves out the checkpoints written later, an acceptance among them (a trail restored from a
    /// backup of that moment has none of them); none: every one counts.</param>
    /// <returns>The anchors.</returns>
    public AuditAnchorBook Read(string trail, string keyId, DateTimeOffset? until = null)
    {
        if (!Directory.Exists(Folder))
        {
            return new AuditAnchorBook([], false, false, null);
        }

        var file = FileOf(trail, keyId);
        var others = Directory.EnumerateFiles(Folder, trail + "-*" + Extension)
            .Any(other => !string.Equals(Path.GetFullPath(other), Path.GetFullPath(file), StringComparison.Ordinal));
        if (!File.Exists(file))
        {
            return new AuditAnchorBook([], others, others, null);
        }

        var lines = DurableLines.Read(file);
        List<AuditCheckpoint> checkpoints = [];
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].Length == 0)
            {
                continue;
            }

            if (Parse(lines[i]) is not { } checkpoint)
            {
                // The last line of a write a crash cut short (no line end yet) is no anchor; any other is damage.
                if (i == lines.Length - 1)
                {
                    continue;
                }

                return new AuditAnchorBook([], others, true, string.Create(CultureInfo.InvariantCulture, $"line {i + 1} of {Path.GetFileName(file)}"));
            }

            if (checkpoint.CreatedAt > until)
            {
                continue;
            }

            if (checkpoint.Kind == AuditCheckpointKind.Accepted)
            {
                checkpoints.Clear();
            }

            checkpoints.Add(checkpoint);
        }

        return new AuditAnchorBook(checkpoints, others, true, null);
    }

    /// <summary>
    /// Appends checkpoints to the trail's file and writes them to the disk. What a crash cut short at the end of the file is
    /// cut off first (review R5-C01: given a line end of its own, the fragment became a damaged line in the middle, which no
    /// verification ever got past): <see cref="Read"/> never counted it, and its checkpoint, which the database holds, is
    /// written again. A checkpoint among the last ones the file holds is not written twice (<see cref="ComparedBytes"/>: a
    /// round reads the whole file once, and appends only what that reading lacked), so the file grows only by new ones; a
    /// line that did stand twice would name the same checkpoint and break nothing.
    /// </summary>
    /// <param name="trail">The trail.</param>
    /// <param name="checkpoints">The checkpoints (committed in the database).</param>
    /// <returns>How many of them were written.</returns>
    public int Append(string trail, IReadOnlyCollection<AuditCheckpoint> checkpoints)
    {
        ArgumentNullException.ThrowIfNull(checkpoints);
        if (checkpoints.Count == 0)
        {
            return 0;
        }

        var written = 0;
        foreach (var group in checkpoints.GroupBy(static c => c.KeyId, StringComparer.Ordinal))
        {
            var file = FileOf(trail, group.Key);
            written += DurableLines.Append(
                file,
                static line => Parse(line) is not null,
                lines =>
                {
                    var held = lines.Select(Parse).OfType<AuditCheckpoint>().Select(static c => c.Id).ToHashSet();
                    return [.. group.Where(c => held.Add(c.Id)).Select(Format)];
                },
                bytes => ReportCutOff(file, bytes),
                ComparedBytes);
        }

        return written;
    }

    /// <summary>
    /// Sets the trail's file aside, unchanged, under a name no reading looks for (the operator accepted the trail although
    /// the file is damaged, review R5-C01): the next checkpoints begin a new one.
    /// </summary>
    /// <param name="trail">The trail.</param>
    /// <param name="keyId">The key's fingerprint.</param>
    /// <param name="acceptance">The acceptance's checkpoint, which makes the name unique.</param>
    /// <returns>The file's new path.</returns>
    public string SetAside(string trail, string keyId, Guid acceptance)
    {
        var file = FileOf(trail, keyId);
        var aside = $"{file}.damaged-{acceptance:N}";
        DurableLines.WhenFree(() =>
        {
            DurableMoves.MoveFile(file, aside);
            return true;
        });
        return aside;
    }

    /// <summary>
    /// The file of a trail under a key.
    /// </summary>
    /// <param name="trail">The trail.</param>
    /// <param name="keyId">The key's fingerprint.</param>
    /// <returns>The path.</returns>
    public string FileOf(string trail, string keyId) => Path.Combine(Folder, $"{trail}-{keyId}{Extension}");

    /// <summary>
    /// Logs the end of a file that was cut off before new checkpoints were appended.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="file">The file's name.</param>
    /// <param name="bytes">How many bytes went.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The copies of the audit chain's checkpoints in {File} ended with {Bytes} bytes that are no whole line (a write a crash cut short, or a line somebody changed): they were cut off and the checkpoints the database holds are written again. If no server crashed while it wrote there, look at who can write into the folder")]
    private static partial void LogCutOff(ILogger logger, string file, int bytes);

    /// <summary>
    /// Reads the line of a checkpoint.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The checkpoint, or <see langword="null"/> when the line is not one.</returns>
    private static AuditCheckpoint? Parse(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            return new AuditCheckpoint(
                root.GetProperty("id").GetGuid(),
                Enum.Parse<AuditCheckpointKind>(Text(root, "kind")),
                root.GetProperty("sequence").GetInt64(),
                Convert.FromHexString(Text(root, "hash")),
                DateTimeOffset.ParseExact(Text(root, "createdAt"), "O", CultureInfo.InvariantCulture, DateTimeStyles.None),
                Text(root, "keyId"),
                Convert.FromHexString(Text(root, "seal")));
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or FormatException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// A text property of a line.
    /// </summary>
    /// <param name="root">The line's object.</param>
    /// <param name="name">The property.</param>
    /// <returns>The text.</returns>
    /// <exception cref="FormatException">When it is no text.</exception>
    private static string Text(JsonElement root, string name)
        => root.GetProperty(name).GetString() ?? throw new FormatException($"The anchor has no {name}.");

    /// <summary>
    /// Tells of an unfinished line cut off the end of a file (review R5-D04): it went without a word before.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="bytes">How many bytes went.</param>
    private void ReportCutOff(string file, int bytes)
    {
        if (logger is not null)
        {
            LogCutOff(logger, Path.GetFileName(file), bytes);
        }
    }
}
