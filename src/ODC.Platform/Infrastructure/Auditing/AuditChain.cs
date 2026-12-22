using System.Buffers.Binary;
using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// The tamper-evident chain of an audit trail (NIST SP 800-92 §4.3.2, PCI DSS 10.3.4, Crosby and Wallach's hash chains):
/// every entry of a trail gets the next number and a keyed hash — HMAC-SHA256 with the trail's link key
/// (<see cref="AuditChainKey"/>) over the number, the hash of the link before it and the entry's canonical content as the
/// database holds it — in <c>audit_links</c>, written by the very transaction that writes the entry, under the trail's
/// lock (<see cref="AppendAsync"/>), so writers never fork it. A sealed checkpoint (<see cref="AuditCheckpoint"/>) records
/// a link's number and hash with a seal of the trail's checkpoint key and is copied outside the database
/// (<see cref="AuditAnchors"/>). The key never reaches the database, so whoever can rewrite the tables — the owner, a
/// superuser — can change, remove, insert or reorder entries but cannot make the chain whole again
/// (<see cref="VerifyAsync"/>), nor shorten or empty it without the copies outside showing it.
/// </summary>
public static class AuditChain
{
    /// <summary>
    /// The name of the platform's trail (the master's).
    /// </summary>
    public const string PlatformTrail = "platform";

    /// <summary>
    /// The columns of an entry the canonical content is read from, in <see cref="ReadRow"/>'s order.
    /// </summary>
    internal const string Columns = "a.id, a.occurred_at, a.action, a.user_id, a.user_name, a.entity_type, a.entity_id, a.details, a.ip_address, a.trace_id, a.user_agent, a.changes::text";

    /// <summary>
    /// The most breaks a verification describes (it counts the rest).
    /// </summary>
    internal const int DescribedBreaks = 20;

    /// <summary>
    /// The entries taken into the chain by one statement when every unchained entry is (<see cref="AdoptAsync"/>).
    /// </summary>
    private const int AdoptBatch = 500;

    /// <summary>
    /// How long one statement of a verification or an adoption may take (a whole trail is read row by row).
    /// </summary>
    private const int CommandTimeoutSeconds = 600;

    /// <summary>
    /// The statement that takes the trail's lock until the end of the transaction (one trail per database).
    /// </summary>
    private const string LockSql = "SELECT pg_advisory_xact_lock(hashtextextended('odc.audit-chain', 0))";

    /// <summary>
    /// The head of the chain: its last link, or — when the archive took every link away — the newest checkpoint the
    /// archive or the operator wrote; none: the beginning.
    /// </summary>
    private const string HeadSql = """
        SELECT sequence, hash FROM (
            (SELECT sequence, hash, 0 AS preference FROM audit_links ORDER BY sequence DESC LIMIT 1)
            UNION ALL
            (SELECT sequence, hash, 1 FROM audit_checkpoints WHERE kind IN ('Archive', 'Accepted') ORDER BY sequence DESC LIMIT 1)) head
        ORDER BY sequence DESC, preference LIMIT 1
        """;

    /// <summary>
    /// Whether the trail's chain began (it has a checkpoint).
    /// </summary>
    private const string BegunSql = "SELECT EXISTS (SELECT 1 FROM audit_checkpoints)";

    /// <summary>
    /// The entries not in the chain.
    /// </summary>
    private const string UnchainedSql = "NOT EXISTS (SELECT 1 FROM audit_links l WHERE l.entry_id = a.id)";

    /// <summary>
    /// Gets the hash before the first link (32 zero bytes).
    /// </summary>
    internal static byte[] Beginning { get; } = new byte[32];

    /// <summary>
    /// The name of a trail in the chain's keys, its checkpoints' files and the audit entries about it: the
    /// organization's identifier (32 hexadecimal digits, which never changes), or <see cref="PlatformTrail"/>.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <returns>The name.</returns>
    public static string TrailOf(Guid? organization) => organization?.ToString("N", CultureInfo.InvariantCulture) ?? PlatformTrail;

    /// <summary>
    /// The keyed hash of a link.
    /// </summary>
    /// <param name="key">The trail's link key.</param>
    /// <param name="sequence">The link's number.</param>
    /// <param name="previous">The hash of the link before it.</param>
    /// <param name="row">The entry as the database holds it.</param>
    /// <returns>The hash (32 bytes).</returns>
    internal static byte[] LinkHash(byte[] key, long sequence, ReadOnlySpan<byte> previous, AuditRow row)
    {
        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key);
        hmac.AppendData("ODC-AUDIT-LINK-1"u8);
        AppendNumber(hmac, sequence);
        hmac.AppendData(previous);
        Span<byte> id = stackalloc byte[16];
        row.Id.TryWriteBytes(id, bigEndian: true, out _);
        hmac.AppendData(id);
        AppendNumber(hmac, Microseconds(row.OccurredAt));
        AppendText(hmac, row.Action);
        AppendText(hmac, row.UserId?.ToString("N", CultureInfo.InvariantCulture));
        AppendText(hmac, row.UserName);
        AppendText(hmac, row.EntityType);
        AppendText(hmac, row.EntityId);
        AppendText(hmac, row.Details);
        AppendText(hmac, row.IpAddress);
        AppendText(hmac, row.TraceId);
        AppendText(hmac, row.UserAgent);
        AppendText(hmac, row.Changes);
        return hmac.GetHashAndReset();
    }

    /// <summary>
    /// The seal of a checkpoint.
    /// </summary>
    /// <param name="key">The trail's checkpoint key.</param>
    /// <param name="kind">What it marks.</param>
    /// <param name="id">Its identifier.</param>
    /// <param name="sequence">The number of the link.</param>
    /// <param name="hash">The hash of the link.</param>
    /// <param name="createdAt">When it was written (to the microsecond, as the database keeps it).</param>
    /// <param name="keyId">The fingerprint of the key.</param>
    /// <returns>The seal (32 bytes).</returns>
    internal static byte[] Seal(byte[] key, AuditCheckpointKind kind, Guid id, long sequence, ReadOnlySpan<byte> hash, DateTimeOffset createdAt, string keyId)
    {
        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key);
        hmac.AppendData("ODC-AUDIT-CHECKPOINT-1"u8);
        AppendText(hmac, kind.ToString());
        Span<byte> identifier = stackalloc byte[16];
        id.TryWriteBytes(identifier, bigEndian: true, out _);
        hmac.AppendData(identifier);
        AppendNumber(hmac, sequence);
        hmac.AppendData(hash);
        AppendNumber(hmac, Microseconds(createdAt));
        AppendText(hmac, keyId);
        return hmac.GetHashAndReset();
    }

    /// <summary>
    /// Whether a checkpoint carries the seal of a key.
    /// </summary>
    /// <param name="checkpoint">The checkpoint.</param>
    /// <param name="key">The chain's key.</param>
    /// <param name="trail">The trail.</param>
    /// <returns><see langword="true"/> when the key sealed it.</returns>
    internal static bool IsSealed(AuditCheckpoint checkpoint, AuditChainKey key, string trail)
        => string.Equals(checkpoint.KeyId, key.Id, StringComparison.Ordinal)
            && CryptographicOperations.FixedTimeEquals(
                Seal(key.CheckpointsOf(trail), checkpoint.Kind, checkpoint.Id, checkpoint.Sequence, checkpoint.Hash, checkpoint.CreatedAt, checkpoint.KeyId),
                checkpoint.Seal);

    /// <summary>
    /// A moment cut to the microsecond (what <c>timestamptz</c> keeps).
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The moment in UTC without its last digit of ticks.</returns>
    internal static DateTimeOffset ToMicroseconds(DateTimeOffset moment)
    {
        var ticks = moment.UtcTicks;
        return new DateTimeOffset(ticks - (ticks % 10), TimeSpan.Zero);
    }

    /// <summary>
    /// Reads an entry's canonical content from a reader positioned on a row of <see cref="Columns"/>.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="at">The column of the identifier.</param>
    /// <returns>The entry.</returns>
    internal static AuditRow ReadRow(NpgsqlDataReader reader, int at) => new(
        reader.GetGuid(at),
        reader.GetFieldValue<DateTimeOffset>(at + 1),
        reader.GetString(at + 2),
        reader.IsDBNull(at + 3) ? null : reader.GetGuid(at + 3),
        TextOrNull(reader, at + 4),
        TextOrNull(reader, at + 5),
        TextOrNull(reader, at + 6),
        TextOrNull(reader, at + 7),
        TextOrNull(reader, at + 8),
        TextOrNull(reader, at + 9),
        TextOrNull(reader, at + 10),
        TextOrNull(reader, at + 11));

    /// <summary>
    /// Takes the given entries of the transaction into the chain (those not in it yet), in the order of their moments:
    /// the entries are read back as the database holds them, then the trail's lock is taken — held until the commit, so
    /// the writers of one trail take their numbers one after another — and the links are written after the head. Before
    /// the trail's chain began (no checkpoint yet) nothing is linked: the beginning takes every entry written before it in
    /// by their moments, so the entries of a trail older than its chain come first and the archive can take them.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction that wrote the entries (its commit is next).</param>
    /// <param name="key">The chain's key.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="ids">The entries.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many entries were taken into the chain.</returns>
    internal static async Task<int> AppendAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, AuditChainKey key, string trail, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return 0;
        }

        var rows = await ReadRowsAsync(connection, transaction, $"a.id = ANY(@ids) AND {UnchainedSql}", 0, [.. ids], cancellationToken);
        if (rows.Count == 0)
        {
            return 0;
        }

        await ExecuteAsync(connection, transaction, LockSql, cancellationToken);
        await using (var begun = new NpgsqlCommand(BegunSql, connection, transaction))
        {
            if (await begun.ExecuteScalarAsync(cancellationToken) is not true)
            {
                return 0;
            }
        }

        await LinkAsync(connection, transaction, key.LinksOf(trail), await HeadAsync(connection, transaction, cancellationToken), rows, cancellationToken);
        return rows.Count;
    }

    /// <summary>
    /// Takes every entry of the trail that is not in the chain into it (the beginning of a trail's chain, or the
    /// operator's acceptance), in the order of their moments, under the trail's lock.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="key">The chain's key.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many entries were taken in, and the head after them.</returns>
    internal static async Task<(long Count, long Sequence, byte[] Hash)> AdoptAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, AuditChainKey key, string trail, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        await ExecuteAsync(connection, transaction, LockSql, cancellationToken);
        var head = await HeadAsync(connection, transaction, cancellationToken);
        long count = 0;
        while (await ReadRowsAsync(connection, transaction, UnchainedSql, AdoptBatch, null, cancellationToken) is { Count: > 0 } rows)
        {
            head = await LinkAsync(connection, transaction, key.LinksOf(trail), head, rows, cancellationToken);
            count += rows.Count;
        }

        return (count, head.Sequence, head.Hash);
    }

    /// <summary>
    /// Takes the trail's lock until the end of the transaction.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal static Task LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
        => ExecuteAsync(connection, transaction, LockSql, cancellationToken);

    /// <summary>
    /// The head of the chain (<see cref="HeadSql"/>).
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number and hash of the last link (0 and <see cref="Beginning"/> before the first).</returns>
    internal static async Task<(long Sequence, byte[] Hash)> HeadAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(HeadSql, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? (reader.GetInt64(0), reader.GetFieldValue<byte[]>(1)) : (0, Beginning);
    }

    /// <summary>
    /// The hash of one link.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="sequence">The link's number.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The hash, or <see langword="null"/> when there is no such link.</returns>
    internal static async Task<byte[]?> LinkHashAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, long sequence, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT hash FROM audit_links WHERE sequence = @sequence", connection, transaction);
        command.Parameters.AddWithValue("sequence", sequence);
        return await command.ExecuteScalarAsync(cancellationToken) as byte[];
    }

    /// <summary>
    /// Writes a sealed checkpoint.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="key">The chain's key.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="kind">What it marks.</param>
    /// <param name="sequence">The number of the link.</param>
    /// <param name="hash">The hash of the link.</param>
    /// <param name="now">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The checkpoint (copy it outside the database once the transaction committed).</returns>
    internal static async Task<AuditCheckpoint> WriteCheckpointAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        AuditChainKey key,
        string trail,
        AuditCheckpointKind kind,
        long sequence,
        byte[] hash,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        var id = Guid.CreateVersion7();
        var createdAt = ToMicroseconds(now);
        var checkpoint = new AuditCheckpoint(id, kind, sequence, hash, createdAt, key.Id, Seal(key.CheckpointsOf(trail), kind, id, sequence, hash, createdAt, key.Id));
        await using var command = new NpgsqlCommand(
            "INSERT INTO audit_checkpoints (id, kind, sequence, hash, created_at, key_id, seal) VALUES (@id, @kind, @sequence, @hash, @created, @key, @seal)",
            connection,
            transaction);
        command.Parameters.AddWithValue("id", checkpoint.Id);
        command.Parameters.AddWithValue("kind", checkpoint.Kind.ToString());
        command.Parameters.AddWithValue("sequence", checkpoint.Sequence);
        command.Parameters.AddWithValue("hash", checkpoint.Hash);
        command.Parameters.AddWithValue("created", checkpoint.CreatedAt);
        command.Parameters.AddWithValue("key", checkpoint.KeyId);
        command.Parameters.AddWithValue("seal", checkpoint.Seal);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return checkpoint;
    }

    /// <summary>
    /// Reads every checkpoint of the trail, oldest first.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The checkpoints.</returns>
    internal static async Task<List<AuditCheckpoint>> ReadCheckpointsAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT id, kind, sequence, hash, created_at, key_id, seal FROM audit_checkpoints ORDER BY created_at, sequence, id", connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        List<AuditCheckpoint> checkpoints = [];
        while (await reader.ReadAsync(cancellationToken))
        {
            checkpoints.Add(new AuditCheckpoint(
                reader.GetGuid(0),
                Enum.TryParse<AuditCheckpointKind>(reader.GetString(1), out var kind) ? kind : (AuditCheckpointKind)(-1),
                reader.GetInt64(2),
                reader.GetFieldValue<byte[]>(3),
                reader.GetFieldValue<DateTimeOffset>(4),
                reader.GetString(5),
                reader.GetFieldValue<byte[]>(6)));
        }

        return checkpoints;
    }

    /// <summary>
    /// Verifies a trail's chain in one snapshot of its database (a read-only repeatable-read transaction of its own):
    /// every checkpoint written since the operator last accepted the trail carries the key's seal; every checkpoint kept
    /// outside the database (<paramref name="anchors"/>) is still in it, unchanged; from the newest checkpoint the
    /// verification may start at — the beginning, the archive's last link or the operator's acceptance; with
    /// <paramref name="full"/> false the newest checkpoint of any kind — every link follows the one before it with no
    /// number missing, its entry exists and its hash is that of the entry's content now; every later checkpoint still
    /// seals the link it named (a rewritten or shortened chain); and, with <paramref name="full"/>, no entry is outside
    /// the chain once it began.
    /// </summary>
    /// <param name="connection">An open connection to the trail's database.</param>
    /// <param name="key">The chain's key.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="anchors">The checkpoints kept outside the database.</param>
    /// <param name="full">Whether to verify from the start rather than from the newest checkpoint, and to look for entries
    /// outside the chain.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What it found.</returns>
    internal static async Task<AuditChainReport> VerifyAsync(NpgsqlConnection connection, AuditChainKey key, string trail, AuditAnchorBook anchors, bool full, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(anchors);
        var report = new AuditChainReport(trail, full);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        await ExecuteAsync(connection, transaction, "SET TRANSACTION READ ONLY", cancellationToken);
        var checkpoints = await ReadCheckpointsAsync(connection, transaction, cancellationToken);
        report.Checkpoints = checkpoints.Count;

        // What the operator accepted ends the verification of what came before it (the key that sealed it is this one).
        var accepted = checkpoints.LastOrDefault(c => c.Kind == AuditCheckpointKind.Accepted && IsSealed(c, key, trail));
        var considered = accepted is null ? checkpoints : [.. checkpoints.Where(c => c.CreatedAt >= accepted.CreatedAt)];
        List<AuditCheckpoint> sealedOnes = [];
        foreach (var checkpoint in considered)
        {
            if (IsSealed(checkpoint, key, trail) && Enum.IsDefined(checkpoint.Kind))
            {
                sealedOnes.Add(checkpoint);
            }
            else
            {
                report.Break(string.Create(CultureInfo.InvariantCulture, $"the checkpoint {checkpoint.Id} (link {checkpoint.Sequence}, {checkpoint.CreatedAt:O}) does not carry the seal of the chain's key: forged, changed or written with another key"));
            }
        }

        report.Sealed = sealedOnes;
        CheckAnchors(report, anchors, checkpoints, accepted);

        var startFrom = full ? sealedOnes.Where(static c => c.Kind is not AuditCheckpointKind.Periodic) : sealedOnes;
        var start = startFrom.MaxBy(static c => c.Sequence);
        var (startSequence, startHash) = start is null ? (0L, Beginning) : (start.Sequence, start.Hash);
        report.Start = startSequence;
        var later = sealedOnes.Where(c => c.Sequence > startSequence).Select(static c => c.Sequence).ToHashSet();
        var hashes = new Dictionary<long, byte[]>();
        await WalkAsync(connection, transaction, key.LinksOf(trail), report, startSequence, startHash, later, hashes, cancellationToken);
        foreach (var checkpoint in sealedOnes.Where(c => c.Sequence > startSequence))
        {
            if (checkpoint.Sequence > report.HeadSequence)
            {
                report.Break(string.Create(CultureInfo.InvariantCulture, $"the chain ends at link {report.HeadSequence}, yet the checkpoint {checkpoint.Id} of {checkpoint.CreatedAt:O} sealed link {checkpoint.Sequence}: entries were removed from its end"));
            }
            else if (hashes.TryGetValue(checkpoint.Sequence, out var hash) && !hash.AsSpan().SequenceEqual(checkpoint.Hash))
            {
                report.Break(string.Create(CultureInfo.InvariantCulture, $"link {checkpoint.Sequence} is not the one the checkpoint {checkpoint.Id} of {checkpoint.CreatedAt:O} sealed: the chain was rewritten"));
            }
        }

        if (full)
        {
            await using var command = new NpgsqlCommand($"SELECT count(*), min(a.occurred_at), max(a.occurred_at) FROM audit_entries a WHERE {UnchainedSql}", connection, transaction) { CommandTimeout = CommandTimeoutSeconds };
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            report.Unchained = reader.GetInt64(0);
            if (report.Unchained > 0 && (checkpoints.Count > 0 || anchors.Any))
            {
                report.Break(string.Create(CultureInfo.InvariantCulture, $"{report.Unchained} entries ({reader.GetFieldValue<DateTimeOffset>(1):O} – {reader.GetFieldValue<DateTimeOffset>(2):O}) are outside the chain: written past it"));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return report;
    }

    /// <summary>
    /// Compares the checkpoints kept outside the database with the database's.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="anchors">The checkpoints kept outside.</param>
    /// <param name="checkpoints">The database's.</param>
    /// <param name="accepted">The operator's newest acceptance, if any.</param>
    private static void CheckAnchors(AuditChainReport report, AuditAnchorBook anchors, List<AuditCheckpoint> checkpoints, AuditCheckpoint? accepted)
    {
        if (anchors.Damaged is { } damaged)
        {
            report.Break($"the checkpoints kept outside the database cannot be read: {damaged}");
        }

        if (anchors.OtherKeys && accepted is null)
        {
            report.Break("the trail was chained with another key (its checkpoints outside the database are kept under another fingerprint) and the operator did not accept it since: the key was lost or replaced");
        }

        var stored = checkpoints.ToDictionary(static c => c.Id);
        foreach (var anchor in anchors.Checkpoints)
        {
            if (!stored.TryGetValue(anchor.Id, out var checkpoint)
                || checkpoint.Kind != anchor.Kind
                || checkpoint.Sequence != anchor.Sequence
                || checkpoint.CreatedAt != anchor.CreatedAt
                || !checkpoint.Hash.AsSpan().SequenceEqual(anchor.Hash)
                || !checkpoint.Seal.AsSpan().SequenceEqual(anchor.Seal))
            {
                report.Break(string.Create(CultureInfo.InvariantCulture, $"the checkpoint {anchor.Id} ({anchor.Kind}, link {anchor.Sequence}, {anchor.CreatedAt:O}) kept outside the database is gone from it or changed"));
            }
        }

        report.Anchored = new HashSet<Guid>(anchors.Checkpoints.Select(static a => a.Id));
    }

    /// <summary>
    /// Walks the links after the start, comparing each with its entry.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The verification's transaction.</param>
    /// <param name="key">The trail's link key.</param>
    /// <param name="report">The report.</param>
    /// <param name="startSequence">The number of the link the verification starts after.</param>
    /// <param name="startHash">Its hash.</param>
    /// <param name="wanted">The numbers whose hashes the checkpoints need.</param>
    /// <param name="hashes">Receives those hashes.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task WalkAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        byte[] key,
        AuditChainReport report,
        long startSequence,
        byte[] startHash,
        HashSet<long> wanted,
        Dictionary<long, byte[]> hashes,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            $"SELECT l.sequence, l.hash, l.entry_id, a.id IS NOT NULL, {Columns} FROM audit_links l LEFT JOIN audit_entries a ON a.id = l.entry_id WHERE l.sequence >= @start ORDER BY l.sequence",
            connection,
            transaction)
        {
            CommandTimeout = CommandTimeoutSeconds,
        };
        command.Parameters.AddWithValue("start", startSequence);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var (expected, previous) = (startSequence + 1, startHash);
        (report.HeadSequence, report.HeadHash) = (startSequence, startHash);
        while (await reader.ReadAsync(cancellationToken))
        {
            var (sequence, hash, entry) = (reader.GetInt64(0), reader.GetFieldValue<byte[]>(1), reader.GetGuid(2));
            if (sequence == startSequence)
            {
                // The link a checkpoint the verification starts at sealed (the archive took its own away).
                if (startSequence > 0 && !hash.AsSpan().SequenceEqual(startHash))
                {
                    report.Break(string.Create(CultureInfo.InvariantCulture, $"link {sequence} is not the one the checkpoint the verification starts at sealed: the chain was rewritten"));
                }

                continue;
            }

            if (sequence != expected)
            {
                report.Break(string.Create(CultureInfo.InvariantCulture, $"links {expected}–{sequence - 1} are missing: entries were removed from the chain"));
            }

            if (!reader.GetBoolean(3))
            {
                report.Break(string.Create(CultureInfo.InvariantCulture, $"the entry {entry} of link {sequence} is missing: it was removed"));
            }
            else
            {
                var row = ReadRow(reader, 4);
                if (!CryptographicOperations.FixedTimeEquals(LinkHash(key, sequence, previous, row), hash))
                {
                    report.Break(string.Create(CultureInfo.InvariantCulture, $"the entry {row.Id} ({row.Action}, {row.OccurredAt:O}) does not match link {sequence}: changed, or moved in the chain"));
                }
            }

            if (wanted.Contains(sequence))
            {
                hashes[sequence] = hash;
            }

            report.Checked++;
            (expected, previous) = (sequence + 1, hash);
            (report.HeadSequence, report.HeadHash) = (sequence, hash);
        }
    }

    /// <summary>
    /// Writes the links of entries after a head.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction (holding the trail's lock).</param>
    /// <param name="key">The trail's link key.</param>
    /// <param name="head">The head.</param>
    /// <param name="rows">The entries, in their order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new head.</returns>
    private static async Task<(long Sequence, byte[] Hash)> LinkAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, byte[] key, (long Sequence, byte[] Hash) head, List<AuditRow> rows, CancellationToken cancellationToken)
    {
        var sequences = new long[rows.Count];
        var entries = new Guid[rows.Count];
        var hashes = new byte[rows.Count][];
        var (sequence, previous) = head;
        for (var i = 0; i < rows.Count; i++)
        {
            sequence++;
            previous = LinkHash(key, sequence, previous, rows[i]);
            (sequences[i], entries[i], hashes[i]) = (sequence, rows[i].Id, previous);
        }

        await using var command = new NpgsqlCommand("INSERT INTO audit_links (sequence, entry_id, hash) SELECT * FROM unnest(@sequences, @entries, @hashes)", connection, transaction);
        command.Parameters.Add(new NpgsqlParameter<long[]>("sequences", sequences));
        command.Parameters.Add(new NpgsqlParameter<Guid[]>("entries", entries));
        command.Parameters.Add(new NpgsqlParameter<byte[][]>("hashes", hashes));
        await command.ExecuteNonQueryAsync(cancellationToken);
        return (sequence, previous);
    }

    /// <summary>
    /// Reads entries, in the order of their moments.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="condition">Which entries.</param>
    /// <param name="limit">At most this many (0: all).</param>
    /// <param name="ids">The value of <c>@ids</c>, if the condition names it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries.</returns>
    private static async Task<List<AuditRow>> ReadRowsAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string condition, int limit, Guid[]? ids, CancellationToken cancellationToken)
    {
        var sql = $"SELECT {Columns} FROM audit_entries a WHERE {condition} ORDER BY a.occurred_at, a.id" + (limit > 0 ? string.Create(CultureInfo.InvariantCulture, $" LIMIT {limit}") : string.Empty);
        await using var command = new NpgsqlCommand(sql, connection, transaction) { CommandTimeout = CommandTimeoutSeconds };
        if (ids is not null)
        {
            command.Parameters.Add(new NpgsqlParameter<Guid[]>("ids", ids));
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        List<AuditRow> rows = [];
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(ReadRow(reader, 0));
        }

        return rows;
    }

    /// <summary>
    /// Runs a statement.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="sql">The statement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// The microseconds of a moment since the Unix epoch.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The microseconds.</returns>
    private static long Microseconds(DateTimeOffset moment) => (moment.UtcTicks - DateTime.UnixEpoch.Ticks) / 10;

    /// <summary>
    /// A text column, or <see langword="null"/>.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="column">The column.</param>
    /// <returns>The text.</returns>
    private static string? TextOrNull(NpgsqlDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);

    /// <summary>
    /// Adds a number (8 bytes, big-endian).
    /// </summary>
    /// <param name="hmac">The hash.</param>
    /// <param name="value">The number.</param>
    private static void AppendNumber(IncrementalHash hmac, long value)
    {
        Span<byte> bytes = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(bytes, value);
        hmac.AppendData(bytes);
    }

    /// <summary>
    /// Adds a text that may be absent: a 0 byte for none, else a 1 byte, its length in UTF-8 bytes (4 bytes, big-endian)
    /// and the bytes, so no two different contents give the same input.
    /// </summary>
    /// <param name="hmac">The hash.</param>
    /// <param name="value">The text.</param>
    private static void AppendText(IncrementalHash hmac, string? value)
    {
        if (value is null)
        {
            hmac.AppendData([0]);
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(value);
        Span<byte> header = stackalloc byte[5];
        header[0] = 1;
        BinaryPrimitives.WriteInt32BigEndian(header[1..], bytes.Length);
        hmac.AppendData(header);
        hmac.AppendData(bytes);
    }
}
