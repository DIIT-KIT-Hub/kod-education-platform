using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.UnitTests.Platform.Infrastructure.Tenancy;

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

        Assert.True(await AuditArchives.ReEncryptAsync(archive.File!, own, platform, Token));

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
        Assert.False(await AuditArchives.ReEncryptAsync(archive.File!, own, platform, Token));
        Assert.Equal(before, await File.ReadAllBytesAsync(archive.File!, Token));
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
        return (connectionString, new AuditArchives(null!, null!, null!, null!, null!, new FakeTimeProvider(Now)));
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
