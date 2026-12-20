using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// The retention of an audit trail: the operator's archive exports the old entries into an encrypted file, writes an
/// entry naming it and only then deletes them, and the trigger keeps the trail append-only for everything else (no
/// update, no truncation, no deletion outside an archiving or of entries newer than its moment).
/// </summary>
/// <param name="database">The test databases of the class (the master's trail is the one archived).</param>
public sealed class AuditArchiveTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The moment before which the entries go.
    /// </summary>
    private static readonly DateTimeOffset Cut = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Old_entries_go_into_an_encrypted_file_and_an_entry_names_it_while_newer_ones_stay()
    {
        var (connectionString, archives) = Prepare();
        await AddAsync(
            Entry(Cut.AddDays(-200), "auth.signed-in"),
            Entry(Cut.AddDays(-1), "users.created"),
            Entry(Cut.AddSeconds(-1), "users.updated"),
            Entry(Cut, "users.deleted"),
            Entry(Cut.AddDays(30), "auth.signed-out"));
        using var folder = new TemporaryFolder();
        var key = EncryptedFile.NewKey();

        var archive = await archives.ArchiveAsync(connectionString, key, "platform", folder.Path, Cut, Token);

        Assert.Equal(3, archive.Count);
        Assert.NotNull(archive.File);
        Assert.Equal([Path.GetFileName(archive.File)], folder.Files());
        Assert.StartsWith("platform-before-20260601-20261208-100000", Path.GetFileName(archive.File), StringComparison.Ordinal);
        Assert.DoesNotContain("users.created", await File.ReadAllTextAsync(archive.File, Token), StringComparison.Ordinal);

        var lines = new List<string>();
        await foreach (var line in AuditArchives.ReadAsync(archive.File, key, Token))
        {
            lines.Add(line);
        }

        Assert.Equal(3, lines.Count);
        Assert.Contains("\"auth.signed-in\"", lines[0], StringComparison.Ordinal);
        Assert.Contains("\"users.created\"", lines[1], StringComparison.Ordinal);
        Assert.Contains("\"users.updated\"", lines[2], StringComparison.Ordinal);
        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await foreach (var unused in AuditArchives.ReadAsync(archive.File, EncryptedFile.NewKey(), Token))
            {
            }
        });

        await using var master = new MasterDbContext(database.MasterOptions);
        var left = await master.AuditEntries.OrderBy(e => e.OccurredAt).ToListAsync(Token);
        Assert.Equal(["users.deleted", "auth.signed-out", AuditActions.AuditArchived], left.Select(e => e.Action));
        var record = left[^1];
        Assert.Equal(Now, record.OccurredAt);
        Assert.Equal(Cut.ToString("O", System.Globalization.CultureInfo.InvariantCulture), record.EntityId);
        Assert.Contains(Path.GetFileName(archive.File), record.Details, StringComparison.Ordinal);
        Assert.Contains(archive.Sha256!, record.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Outside_an_archiving_the_trail_can_be_neither_changed_nor_deleted_nor_truncated()
    {
        var (connectionString, _) = Prepare();
        await AddAsync(Entry(Cut.AddDays(-10), "users.created"));

        foreach (var sql in new[]
        {
            "UPDATE audit_entries SET details = 'changed'",
            "DELETE FROM audit_entries",
            "TRUNCATE audit_entries",
        })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connectionString, sql));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }

        await using var master = new MasterDbContext(database.MasterOptions);
        Assert.Equal("Створено", (await master.AuditEntries.SingleAsync(Token)).Details);
    }

    [Fact]
    public async Task An_archiving_entry_lets_only_older_entries_of_its_own_transaction_go()
    {
        var (connectionString, _) = Prepare();
        await AddAsync(Entry(Cut.AddDays(-10), "users.created"), Entry(Cut.AddDays(10), "users.updated"));

        // An archiving entry written earlier (another transaction) opens nothing.
        await ExecuteAsync(connectionString, $"INSERT INTO audit_entries (id, occurred_at, action, entity_id) VALUES (gen_random_uuid(), now(), '{AuditActions.AuditArchived}', '{Cut.AddYears(1):O}')");
        var later = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connectionString, "DELETE FROM audit_entries WHERE action = 'users.created'"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, later.SqlState);

        // In its own transaction it opens only the entries older than its moment.
        var newer = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            connectionString,
            $"INSERT INTO audit_entries (id, occurred_at, action, entity_id) VALUES (gen_random_uuid(), now(), '{AuditActions.AuditArchived}', '{Cut:O}'); DELETE FROM audit_entries WHERE action = 'users.updated'"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, newer.SqlState);

        await ExecuteAsync(
            connectionString,
            $"INSERT INTO audit_entries (id, occurred_at, action, entity_id) VALUES (gen_random_uuid(), now(), '{AuditActions.AuditArchived}', '{Cut:O}'); DELETE FROM audit_entries WHERE action = 'users.created'");
        await using var master = new MasterDbContext(database.MasterOptions);
        var left = await master.AuditEntries.Select(e => e.Action).ToListAsync(Token);
        Assert.Equal([AuditActions.AuditArchived, AuditActions.AuditArchived, "users.updated"], left.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_writer_who_does_not_own_the_trail_deletes_nothing_even_with_an_archiving_entry_of_its_own()
    {
        // Review R5-Q05: an archiving entry is an ordinary row; a role that may write the trail (here even holding DELETE,
        // which the organizations' application role never does) inserts one and is still refused: only the owner deletes.
        var (connectionString, _) = Prepare();
        await AddAsync(Entry(Cut.AddDays(-10), "users.created"));
        var writer = $"odc_tests_writer_{Guid.NewGuid():N}";
        await ExecuteAsync(connectionString, $"CREATE ROLE {writer} NOLOGIN; GRANT SELECT, INSERT, DELETE ON audit_entries TO {writer}; GRANT {writer} TO CURRENT_USER");
        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(Token);
            await using var transaction = await connection.BeginTransactionAsync(Token);
            await using (var become = new NpgsqlCommand($"SET LOCAL ROLE {writer}", connection, transaction))
            {
                await become.ExecuteNonQueryAsync(Token);
            }

            await using (var forge = new NpgsqlCommand($"INSERT INTO audit_entries (id, occurred_at, action, entity_id) VALUES (gen_random_uuid(), now(), '{AuditActions.AuditArchived}', '{Cut:O}')", connection, transaction))
            {
                await forge.ExecuteNonQueryAsync(Token);
            }

            await using var delete = new NpgsqlCommand("DELETE FROM audit_entries WHERE action = 'users.created'", connection, transaction);
            var refused = await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync(Token));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
            Assert.Contains("append-only", refused.MessageText, StringComparison.Ordinal);
        }
        finally
        {
            await ExecuteAsync(connectionString, $"REVOKE ALL ON audit_entries FROM {writer}; DROP ROLE {writer}");
        }

        await using var master = new MasterDbContext(database.MasterOptions);
        Assert.Equal(["users.created"], await master.AuditEntries.Select(e => e.Action).ToListAsync(Token));
    }

    [Fact]
    public async Task Today_is_not_archived_and_a_trail_with_nothing_that_old_leaves_no_file_and_no_entry()
    {
        var (connectionString, archives) = Prepare();
        await AddAsync(Entry(Cut.AddDays(1), "users.created"));
        using var folder = new TemporaryFolder();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            archives.ArchiveAsync(connectionString, EncryptedFile.NewKey(), "platform", folder.Path, Now, Token));
        var archive = await archives.ArchiveAsync(connectionString, EncryptedFile.NewKey(), "platform", folder.Path, Cut, Token);

        Assert.Equal(new AuditArchive(null, 0, null), archive);
        Assert.Empty(folder.Files());
        await using var master = new MasterDbContext(database.MasterOptions);
        Assert.Equal(["users.created"], await master.AuditEntries.Select(e => e.Action).ToListAsync(Token));
    }

    [Fact]
    public async Task A_failed_archiving_deletes_nothing_and_leaves_no_file()
    {
        var (connectionString, archives) = Prepare();
        await AddAsync(Entry(Cut.AddDays(-1), "users.created"));

        // The trail of this database is not open to deletions (no trigger function that knows archiving entries).
        await ExecuteAsync(
            connectionString,
            "CREATE OR REPLACE FUNCTION audit_entries_append_only() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'append-only' USING ERRCODE = 'insufficient_privilege'; END $$;");
        using var folder = new TemporaryFolder();

        await Assert.ThrowsAsync<PostgresException>(() =>
            archives.ArchiveAsync(connectionString, EncryptedFile.NewKey(), "platform", folder.Path, Cut, Token));

        Assert.Empty(folder.Files());
        await using var master = new MasterDbContext(database.MasterOptions);
        Assert.Equal(["users.created"], await master.AuditEntries.Select(e => e.Action).ToListAsync(Token));
    }

    [Fact]
    public async Task A_trail_larger_than_one_batch_goes_in_batches_under_one_archiving_entry()
    {
        // Review R4-Q02: the deletion goes in batches (each statement with the long limit), all of them in the
        // transaction of the one archiving entry, so the trigger lets each of them go.
        var (connectionString, archives) = Prepare();
        var count = (AuditArchives.DeleteBatchSize * 2) + 1;
        await ExecuteAsync(
            connectionString,
            $"INSERT INTO audit_entries (id, occurred_at, action, entity_id) SELECT gen_random_uuid(), TIMESTAMPTZ '{Cut.AddDays(-30):O}' + make_interval(secs => n), 'users.updated', n::text FROM generate_series(1, {count}) AS n");
        await AddAsync(Entry(Cut.AddDays(1), "users.created"));
        using var folder = new TemporaryFolder();
        var key = EncryptedFile.NewKey();

        var archive = await archives.ArchiveAsync(connectionString, key, "platform", folder.Path, Cut, Token);

        Assert.Equal(count, archive.Count);
        var lines = 0;
        await foreach (var unused in AuditArchives.ReadAsync(archive.File!, key, Token))
        {
            lines++;
        }

        Assert.Equal(count, lines);
        await using var master = new MasterDbContext(database.MasterOptions);
        Assert.Equal(["users.created", AuditActions.AuditArchived], await master.AuditEntries.OrderBy(e => e.OccurredAt).Select(e => e.Action).ToListAsync(Token));
    }

    [Fact]
    public async Task An_archive_given_to_another_key_reads_back_the_same_and_one_the_key_does_not_open_stays()
    {
        // Review R5-Q01: the archives of an organization being deleted go to the platform's key under the same name.
        var (connectionString, archives) = Prepare();
        await AddAsync(Entry(Cut.AddDays(-2), "users.created"), Entry(Cut.AddDays(-1), "users.updated"));
        using var folder = new TemporaryFolder();
        var own = EncryptedFile.NewKey();
        var platform = EncryptedFile.NewKey();
        var archive = await archives.ArchiveAsync(connectionString, own, "org", folder.Path, Cut, Token);

        Assert.Equal(ArchiveAdoption.Adopted, await AuditArchives.ReEncryptAsync(archive.File!, own, platform, Token));

        Assert.Equal([Path.GetFileName(archive.File!)], folder.Files());
        var lines = new List<string>();
        await foreach (var line in AuditArchives.ReadAsync(archive.File!, platform, Token))
        {
            lines.Add(line);
        }

        Assert.Equal(2, lines.Count);
        Assert.Contains("\"users.updated\"", lines[1], StringComparison.Ordinal);
        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await foreach (var unused in AuditArchives.ReadAsync(archive.File!, own, Token))
            {
            }
        });

        // Done again (a deletion finished by the next round): the old key opens nothing, the file stays as it is.
        var before = await File.ReadAllBytesAsync(archive.File!, Token);
        Assert.Equal(ArchiveAdoption.NotOpened, await AuditArchives.ReEncryptAsync(archive.File!, own, platform, Token));
        Assert.Equal(before, await File.ReadAllBytesAsync(archive.File!, Token));
    }

    [Fact]
    public async Task The_trail_of_a_deleted_organization_is_kept_in_one_archive_however_often_the_deletion_is_tried()
    {
        // Review R4-V04: a deletion tried again finds its archive with the same entries and writes nothing new.
        var (connectionString, _) = Prepare();
        await AddAsync(Entry(Cut.AddDays(-2), "users.created"), Entry(Cut.AddDays(-1), "users.updated"));
        using var folder = new TemporaryFolder();
        var key = EncryptedFile.NewKey();
        var file = Path.Combine(folder.Path, "org-deleted-0123456789abcdef0123456789abcdef.jsonl.odc");

        var first = await AuditArchives.KeepTrailAsync(connectionString, key, file, null, Token);
        var bytes = await File.ReadAllBytesAsync(file, Token);
        var again = await AuditArchives.KeepTrailAsync(connectionString, key, file, null, Token);

        Assert.False(first.Reused);
        Assert.True(again.Reused);
        Assert.Equal(first.Sha256, again.Sha256);
        Assert.Equal(2, again.Count);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(file, Token));
        Assert.Equal([Path.GetFileName(file)], folder.Files());

        // The trail grew meanwhile (the deletion's own entries): the archive is replaced, still one file.
        await AddAsync(Entry(Cut.AddDays(1), "users.deleted"));
        var grown = await AuditArchives.KeepTrailAsync(connectionString, key, file, null, Token);

        Assert.False(grown.Reused);
        Assert.Equal(3, grown.Count);
        Assert.NotEqual(first.Sha256, grown.Sha256);
        Assert.Equal([Path.GetFileName(file)], folder.Files());
    }

    [Fact]
    public async Task A_damaged_export_of_a_deleted_organizations_trail_is_replaced_by_a_fresh_one_and_reported()
    {
        // Review R4-W03: an earlier attempt's export cut off on the disk (its first chunk opens, a later one is missing)
        // made every further attempt of the deletion fail; the database still holds the whole trail, so it is exported again.
        var (connectionString, _) = Prepare();
        await AddAsync([.. Enumerable.Range(0, 3000).Select(day => Entry(Cut.AddMinutes(-day - 1), "users.updated"))]);
        using var folder = new TemporaryFolder();
        var key = EncryptedFile.NewKey();
        var file = Path.Combine(folder.Path, "org-deleted-0123456789abcdef0123456789abcdef.jsonl.odc");
        var first = await AuditArchives.KeepTrailAsync(connectionString, key, file, null, Token);
        Assert.False(first.ReplacedDamaged);
        await using (var cut = new FileStream(file, FileMode.Open))
        {
            cut.SetLength(cut.Length - 100);
        }

        var again = await AuditArchives.KeepTrailAsync(connectionString, key, file, null, Token);

        Assert.True(again.ReplacedDamaged);
        Assert.False(again.Reused);
        Assert.Equal(first.Sha256, again.Sha256);
        Assert.Equal(3000, await CountAsync(file, key));
        Assert.Equal([Path.GetFileName(file)], folder.Files());

        // Whole again: the next attempt reuses it and reports nothing.
        var third = await AuditArchives.KeepTrailAsync(connectionString, key, file, null, Token);
        Assert.True(third.Reused);
        Assert.False(third.ReplacedDamaged);
    }

    [Fact]
    public async Task A_lost_lock_stops_the_export_before_the_archive_is_put_in_place()
    {
        // Review R5-W02: the session holding the deletion's lock was ended (an idle timeout, a terminated backend), so
        // another server may be at work; the step that cannot be undone is not taken.
        var (connectionString, _) = Prepare();
        await AddAsync(Entry(Cut.AddDays(-2), "users.created"));
        using var folder = new TemporaryFolder();
        var file = Path.Combine(folder.Path, "org-deleted-0123456789abcdef0123456789abcdef.jsonl.odc");
        await using var held = await MasterLocks.TakeAsync(connectionString, MasterLocks.LifecycleOf(Guid.NewGuid()), wait: true, Token);
        Assert.NotNull(held);
        await held.EnsureHeldAsync(Token);

        await ExecuteAsync(connectionString, $"SELECT pg_terminate_backend({held.ProcessId})");

        var lost = await Assert.ThrowsAsync<InvalidOperationException>(() => AuditArchives.KeepTrailAsync(connectionString, EncryptedFile.NewKey(), file, held, Token));
        Assert.Contains("was lost", lost.Message, StringComparison.Ordinal);
        Assert.Empty(folder.Files());
    }

    [Fact]
    public async Task A_lock_survives_an_idle_session_timeout_and_is_confirmed_held_until_it_is_given_back()
    {
        // Review R5-W02: a lock's session turns the idle timeouts off for itself (and keeps the connection alive), so a
        // server or role setting idle_session_timeout cannot end it while the work it guards goes on.
        var (connectionString, _) = Prepare();
        var databaseName = new NpgsqlConnectionStringBuilder(connectionString).Database!;
        Assert.Equal(MasterLocks.KeepAliveSeconds, new NpgsqlConnectionStringBuilder(MasterLocks.SessionOf(connectionString)).KeepAlive);
        Assert.False(new NpgsqlConnectionStringBuilder(MasterLocks.SessionOf(connectionString)).Pooling);

        // Review R5-Z02: Npgsql's keepalive is silent while the session waits in pg_advisory_lock, so the system's TCP
        // keepalive covers it; a Unix domain socket has no TCP options (setting them fails the connection).
        var session = new NpgsqlConnectionStringBuilder(MasterLocks.SessionOf("Host=db.example.com;Database=odc;Username=odc;Password=x"));
        Assert.Equal((true, MasterLocks.KeepAliveSeconds, MasterLocks.KeepAliveSeconds), (session.TcpKeepAlive, session.TcpKeepAliveTime, session.TcpKeepAliveInterval));
        Assert.False(new NpgsqlConnectionStringBuilder(MasterLocks.SessionOf("Host=/var/run/postgresql;Database=odc;Username=odc")).TcpKeepAlive);
        await ExecuteAsync(connectionString, $"ALTER DATABASE \"{databaseName}\" SET idle_session_timeout = '1s'");
        try
        {
            await using var held = await MasterLocks.TakeAsync(connectionString, MasterLocks.LifecycleOf(Guid.NewGuid()), wait: true, Token);
            Assert.NotNull(held);

            // Idle on purpose, three times the timeout: without the lock's own settings the server ends the session.
            await Task.Delay(TimeSpan.FromSeconds(3), Token);
            await held.EnsureHeldAsync(Token);
        }
        finally
        {
            await ExecuteAsync(connectionString, $"ALTER DATABASE \"{databaseName}\" RESET idle_session_timeout");

            // The pooled connections opened meanwhile carry the timeout: none of them is handed out again.
            NpgsqlConnection.ClearPool(new NpgsqlConnection(connectionString));
        }
    }

    [Fact]
    public async Task An_organizations_archive_names_it_and_its_deletion_finds_its_archives_under_any_code_it_had()
    {
        // Review R5-V04: the code changes with the root unit's name; the identifier in the name and the key do not.
        var (connectionString, archives) = Prepare();
        await AddAsync(Entry(Cut.AddDays(-2), "users.created"));
        using var folder = new TemporaryFolder();
        var organization = Guid.NewGuid();
        var other = Guid.NewGuid();
        var archive = await archives.ArchiveAsync(connectionString, EncryptedFile.NewKey(), "old", organization, folder.Path, Cut, Token);

        Assert.EndsWith($"-{organization:N}.jsonl.odc", archive.File!, StringComparison.Ordinal);
        Assert.StartsWith("old-before-", Path.GetFileName(archive.File!), StringComparison.Ordinal);
        Assert.Equal($"{organization:N}", AuditArchives.OwnerOf(Path.GetFileName(archive.File!)));

        // An archive written before the names carried the identifier (under a former code), and one of another organization.
        var legacy = Path.Combine(folder.Path, "former-before-20260101-20260102-030405.jsonl.odc");
        var foreign = Path.Combine(folder.Path, $"new-before-20260101-20260102-030405-{other:N}.jsonl.odc");
        await File.WriteAllBytesAsync(legacy, [1], Token);
        await File.WriteAllBytesAsync(foreign, [1], Token);

        Assert.Null(AuditArchives.OwnerOf(Path.GetFileName(legacy)));
        Assert.Equal([legacy, archive.File!], AuditArchives.ArchivesPossiblyOf(folder.Path, organization));
        Assert.Equal([legacy, foreign], AuditArchives.ArchivesPossiblyOf(folder.Path, other));
    }

    [Fact]
    public async Task A_damaged_archive_of_an_organization_being_deleted_is_set_aside_unchanged_and_the_others_are_adopted()
    {
        // Reviews R4-V05, R5-V05: one truncated archive made every attempt of the deletion fail for ever.
        using var folder = new TemporaryFolder();
        var organization = Guid.NewGuid();
        var own = EncryptedFile.NewKey();
        var platform = EncryptedFile.NewKey();
        string Named(string moment) => Path.Combine(folder.Path, $"org-before-20260101-{moment}-{organization:N}.jsonl.odc");

        // Whole; cut in its last chunk (the key opens the first); damaged at its very beginning; the platform's already.
        var whole = await WriteArchiveAsync(Named("20260102-010000"), own, 3);
        var truncated = await WriteArchiveAsync(Named("20260103-010000"), own, 5000);
        await using (var cut = new FileStream(truncated, FileMode.Open))
        {
            cut.SetLength(cut.Length - 100);
        }

        var garbage = Named("20260104-010000");
        await File.WriteAllBytesAsync(garbage, [1, 2, 3], Token);
        var adoptedBefore = await WriteArchiveAsync(Named("20260105-010000"), platform, 2);
        var truncatedBytes = await File.ReadAllBytesAsync(truncated, Token);
        var adoptedBytes = await File.ReadAllBytesAsync(adoptedBefore, Token);
        List<DamagedArchive> recorded = [];
        Task Record(DamagedArchive damaged)
        {
            // Recorded before it is moved: the file is still where it was.
            Assert.True(File.Exists(Path.Combine(folder.Path, damaged.Name)));
            recorded.Add(damaged);
            return Task.CompletedTask;
        }

        Assert.Equal(1, await AuditArchives.AdoptArchivesAsync(folder.Path, organization, own, platform, Record, Token));

        Assert.Equal([Path.GetFileName(truncated), Path.GetFileName(garbage)], recorded.Select(static d => d.Name));
        Assert.Equal([Path.GetFileName(truncated) + ".damaged", Path.GetFileName(garbage) + ".damaged"], recorded.Select(static d => d.SetAsideAs));

        // Review R4-X07: what still reads of the truncated one — the whole entries of its intact chunks — is the platform's
        // now, beside it; nothing read of the other.
        var partial = Path.Combine(folder.Path, $"org-before-20260101-20260103-010000-{organization:N}.partial.jsonl.odc");
        var written = Entries(0, 5000);
        var intact = (written.Length - 1) / EncryptedFile.ChunkSize;
        var expected = written[..(intact * EncryptedFile.ChunkSize)].Count(static b => b == (byte)'\n');
        Assert.Equal((Path.GetFileName(partial), (long)expected), (recorded[0].RescuedAs, recorded[0].Rescued));
        Assert.Equal(expected, await CountAsync(partial, platform));
        Assert.Equal((null, 0L), (recorded[1].RescuedAs, recorded[1].Rescued));
        Assert.Equal(5, folder.Files().Count);
        Assert.Equal(truncatedBytes, await File.ReadAllBytesAsync(truncated + ".damaged", Token));
        Assert.False(File.Exists(truncated));
        Assert.False(File.Exists(garbage));
        Assert.Equal(adoptedBytes, await File.ReadAllBytesAsync(adoptedBefore, Token));
        Assert.Equal(3, await CountAsync(whole, platform));

        // The deletion tried again finds nothing more to do.
        recorded.Clear();
        Assert.Equal(0, await AuditArchives.AdoptArchivesAsync(folder.Path, organization, own, platform, Record, Token));
        Assert.Empty(recorded);
        Assert.Equal(expected, await CountAsync(partial, platform));
        Assert.Equal(ArchiveAdoption.Damaged, await AuditArchives.ReEncryptAsync(truncated + ".damaged", own, platform, Token));
    }

    [Fact]
    public async Task A_chunk_lost_in_the_middle_of_an_archive_takes_only_its_own_entries()
    {
        // Review R4-X07: the chunks are authenticated one by one. A line the lost chunk cuts goes with it, on both sides.
        using var folder = new TemporaryFolder();
        var organization = Guid.NewGuid();
        var own = EncryptedFile.NewKey();
        var platform = EncryptedFile.NewKey();
        var file = await WriteArchiveAsync(Path.Combine(folder.Path, $"org-before-20260101-20260102-010000-{organization:N}.jsonl.odc"), own, 5000);
        await using (var damaged = new FileStream(file, FileMode.Open))
        {
            damaged.Position = EncryptedFile.HeaderSize + EncryptedFile.ChunkSize + EncryptedFile.TagSize + 1000;
            damaged.Write([1, 2, 3, 4]);
        }

        DamagedArchive? recorded = null;
        await AuditArchives.AdoptArchivesAsync(
            folder.Path,
            organization,
            own,
            platform,
            damaged =>
            {
                recorded = damaged;
                return Task.CompletedTask;
            },
            Token);

        var content = Entries(0, 5000);
        var before = System.Text.Encoding.UTF8.GetString(content[..EncryptedFile.ChunkSize]).Split('\n')[..^1];
        var after = System.Text.Encoding.UTF8.GetString(content[(2 * EncryptedFile.ChunkSize)..]).Split('\n')[1..^1];
        List<string> rescued = [];
        await foreach (var line in AuditArchives.ReadAsync(Path.Combine(folder.Path, recorded!.RescuedAs!), platform, Token))
        {
            rescued.Add(line);
        }

        Assert.Equal([.. before, .. after], rescued);
        Assert.Equal(rescued.Count, recorded.Rescued);
    }

    [Fact]
    public async Task The_lock_of_a_trails_archives_is_waited_for_only_as_long_as_the_caller_says()
    {
        // Review R4-W05: the background deletion waited for an operator's archive without a bound.
        var (connectionString, _) = Prepare();
        var archives = new AuditArchives(null!, new MasterDatabase(connectionString, new DatabaseOptions()), null!, null!, null!, null!, new FakeTimeProvider(Now));
        var organization = Guid.NewGuid();
        await using (var held = await archives.LockTrailAsync(organization, Timeout.InfiniteTimeSpan, Token))
        {
            Assert.NotNull(held);
            Assert.Null(await archives.LockTrailAsync(organization, TimeSpan.Zero, Token));
            Assert.Null(await archives.LockTrailAsync(organization, TimeSpan.FromMilliseconds(100), Token));
            await using var other = await archives.LockTrailAsync(Guid.NewGuid(), TimeSpan.Zero, Token);
            Assert.NotNull(other);
        }

        await using var free = await archives.LockTrailAsync(organization, TimeSpan.Zero, Token);
        Assert.NotNull(free);
    }

    /// <summary>
    /// The entries <see cref="WriteArchiveAsync"/> writes, as the archive holds them.
    /// </summary>
    /// <param name="from">The first entry.</param>
    /// <param name="to">The entry after the last.</param>
    /// <returns>The lines in UTF-8.</returns>
    private static byte[] Entries(int from, int to)
        => System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(from, to - from).Select(static entry => $"{{\"action\":\"users.updated\",\"entry\":{entry}}}\n")));

    /// <summary>
    /// Writes an archive of a number of entries.
    /// </summary>
    /// <param name="file">Where it goes.</param>
    /// <param name="key">Its key.</param>
    /// <param name="entries">How many entries.</param>
    /// <returns>Its path.</returns>
    private static async Task<string> WriteArchiveAsync(string file, byte[] key, int entries)
    {
        await using var target = File.Create(file);
        using var writer = EncryptedFile.Write(target, key, AuditArchives.Binding);
        for (var entry = 0; entry < entries; entry++)
        {
            await writer.WriteAsync(Entries(entry, entry + 1), Token);
        }

        await writer.CompleteAsync(Token);
        return file;
    }

    /// <summary>
    /// Counts the entries of an archive.
    /// </summary>
    /// <param name="file">The archive.</param>
    /// <param name="key">Its key.</param>
    /// <returns>The number of entries.</returns>
    private static async Task<int> CountAsync(string file, byte[] key)
    {
        var count = 0;
        await foreach (var unused in AuditArchives.ReadAsync(file, key, Token))
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// An entry of the trail.
    /// </summary>
    /// <param name="occurredAt">When it happened.</param>
    /// <param name="action">What happened.</param>
    /// <returns>The entry.</returns>
    private static AuditEntry Entry(DateTimeOffset occurredAt, string action) =>
        new(occurredAt, action, Guid.NewGuid(), "admin@odc.local", "User", Guid.NewGuid().ToString(), "Створено", "127.0.0.1");

    /// <summary>
    /// Runs a statement on the test database.
    /// </summary>
    /// <param name="connectionString">The connection.</param>
    /// <param name="sql">The statement.</param>
    /// <returns>A task.</returns>
    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Token);
    }

    /// <summary>
    /// Empties the master database, puts the trigger of the trail in place and creates the archives.
    /// </summary>
    /// <returns>The master's connection and the archives.</returns>
    private (string ConnectionString, AuditArchives Archives) Prepare()
    {
        database.Reset();
        using var master = new MasterDbContext(database.MasterOptions);
        master.Database.ExecuteSqlRaw(AuditArchives.AppendOnlySql);
        var connectionString = master.Database.GetConnectionString()!;
        return (connectionString, new AuditArchives(null!, null!, null!, null!, null!, null!, new FakeTimeProvider(Now)));
    }

    /// <summary>
    /// Adds entries to the master's trail.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <returns>A task.</returns>
    private async Task AddAsync(params AuditEntry[] entries)
    {
        await using var master = new MasterDbContext(database.MasterOptions);
        master.AuditEntries.AddRange(entries);
        await master.SaveChangesAsync(Token);
    }
}
