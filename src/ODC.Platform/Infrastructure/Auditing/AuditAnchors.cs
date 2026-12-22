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
public sealed class AuditAnchors(string folder)
{
    /// <summary>
    /// The end of the name of a file of anchors.
    /// </summary>
    private const string Extension = ".jsonl";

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

        var lines = File.ReadAllText(file, Encoding.UTF8).Split('\n');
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
    /// Appends checkpoints to the trail's file and writes them to the disk.
    /// </summary>
    /// <param name="trail">The trail.</param>
    /// <param name="checkpoints">The checkpoints (committed in the database).</param>
    public void Append(string trail, IReadOnlyCollection<AuditCheckpoint> checkpoints)
    {
        ArgumentNullException.ThrowIfNull(checkpoints);
        if (checkpoints.Count == 0)
        {
            return;
        }

        DurableMoves.CreatePrivateFolder(Folder);
        foreach (var group in checkpoints.GroupBy(static c => c.KeyId, StringComparer.Ordinal))
        {
            var file = FileOf(trail, group.Key);
            var created = !File.Exists(file);
            using (var stream = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                // A line a crash cut short gets its end first, so the new ones stand on lines of their own.
                var text = new StringBuilder();
                if (stream.Length > 0)
                {
                    stream.Seek(-1, SeekOrigin.End);
                    if (stream.ReadByte() != '\n')
                    {
                        text.Append('\n');
                    }
                }

                foreach (var checkpoint in group)
                {
                    text.Append(Format(checkpoint)).Append('\n');
                }

                stream.Seek(0, SeekOrigin.End);
                stream.Write(Encoding.UTF8.GetBytes(text.ToString()));
                stream.Flush(flushToDisk: true);
            }

            if (created)
            {
                DurableMoves.Sync(Folder);
            }
        }
    }

    /// <summary>
    /// The file of a trail under a key.
    /// </summary>
    /// <param name="trail">The trail.</param>
    /// <param name="keyId">The key's fingerprint.</param>
    /// <returns>The path.</returns>
    public string FileOf(string trail, string keyId) => Path.Combine(Folder, $"{trail}-{keyId}{Extension}");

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
}
