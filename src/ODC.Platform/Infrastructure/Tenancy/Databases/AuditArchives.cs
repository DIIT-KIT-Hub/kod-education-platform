using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The retention of the audit trails, run only by the operator (command <c>audit-archive</c>; nothing removes entries on
/// its own, so by default the trails keep everything). The entries of a trail older than a moment are exported into an
/// encrypted file (one JSON object per line, the trail's own key: the organization's file key, the platform's key for
/// the master's trail) under <c>Organizations:BackupRoot/audit</c>, the file is read back and compared, and only then, in
/// the same transaction as the export, an <see cref="AuditActions.AuditArchived"/> entry naming the moment, the file and
/// the SHA-256 of its content is written and the exported rows are deleted. The trigger <c>audit_entries_append_only</c>
/// (<see cref="AppendOnlySql"/>, in the master and every organization's database) lets a deletion through only for rows
/// older than the moment of an archiving entry of the same transaction: the trail stays append-only for everyone else,
/// and every removal leaves its own entry behind. An organization's trail is archived as its database's owner (the
/// application role may only read and add). Before a deleted organization's database is dropped, its whole trail is kept
/// the same way with the platform's key (<see cref="KeepTrailOfAsync"/>, review I8.4): the platform keeps it after the
/// organization's key is gone, and the operator reads it with <c>audit-archive show platform FILE</c>.
/// </summary>
/// <param name="databases">Where the organizations' databases are.</param>
/// <param name="keys">The keys of the files.</param>
/// <param name="scopes">Creates the scope of the master database.</param>
/// <param name="options">The settings (the backup folder).</param>
/// <param name="environment">The host environment (the content root).</param>
/// <param name="time">The clock.</param>
public sealed class AuditArchives(
    OrganizationDatabases databases,
    FileKeys keys,
    IServiceScopeFactory scopes,
    IOptions<OrganizationOptions> options,
    IHostEnvironment environment,
    TimeProvider time)
{
    /// <summary>
    /// What an archive is bound to (its key opens nothing else).
    /// </summary>
    public const string Binding = "audit-archive.jsonl";

    /// <summary>
    /// The trigger of every audit trail: no update and no truncation, and a deletion only of rows older than the moment
    /// of an <see cref="AuditActions.AuditArchived"/> entry written by the same transaction.
    /// </summary>
    public const string AppendOnlySql =
        """
        CREATE OR REPLACE FUNCTION audit_entries_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP = 'DELETE' AND EXISTS (
                SELECT 1 FROM audit_entries archived
                WHERE archived.action = 'audit.archived'
                  AND archived.xmin = pg_current_xact_id()::xid
                  -- CASE keeps the cast to the archiving entries whatever plan the server picks.
                  AND OLD.occurred_at < CASE WHEN archived.action = 'audit.archived' THEN archived.entity_id::timestamptz END) THEN
                RETURN OLD;
            END IF;
            RAISE EXCEPTION 'audit_entries is append-only' USING ERRCODE = 'insufficient_privilege';
        END
        $$;
        DROP TRIGGER IF EXISTS audit_entries_append_only ON audit_entries;
        DROP TRIGGER IF EXISTS audit_entries_no_truncate ON audit_entries;
        CREATE TRIGGER audit_entries_append_only BEFORE UPDATE OR DELETE ON audit_entries
            FOR EACH ROW EXECUTE FUNCTION audit_entries_append_only();
        CREATE TRIGGER audit_entries_no_truncate BEFORE TRUNCATE ON audit_entries
            FOR EACH STATEMENT EXECUTE FUNCTION audit_entries_append_only();
        """;

    /// <summary>
    /// The name of the platform's trail in the file names.
    /// </summary>
    public const string PlatformTrail = "platform";

    /// <summary>
    /// How long the reading of a trail may take (a large one is read row by row).
    /// </summary>
    private const int CommandTimeoutSeconds = 600;

    /// <summary>
    /// Gets the folder of the archives (<c>Organizations:BackupRoot/audit</c>).
    /// </summary>
    public string Folder => Path.Combine(Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.Value.BackupRoot)), "audit");

    /// <summary>
    /// Archives the entries of a trail older than a moment.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="before">The moment: entries that occurred before it go (at the latest the start of today, UTC).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The archive (no file when nothing was that old).</returns>
    public async Task<AuditArchive> ArchiveAsync(Organization? organization, DateTimeOffset before, CancellationToken cancellationToken)
    {
        var (connectionString, key) = await OpenAsync(organization, cancellationToken);
        return await ArchiveAsync(connectionString, key, organization?.Code.ToLowerInvariant() ?? PlatformTrail, Folder, before, cancellationToken);
    }

    /// <summary>
    /// Keeps the whole audit trail of an organization that is being deleted, before its database is dropped: every entry
    /// into an archive encrypted with the platform's key (the organization's key goes with it), read back and compared.
    /// Nothing is deleted from the trail: the database goes as a whole.
    /// </summary>
    /// <param name="organization">The organization (its database still exists).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The archive (no file when the trail was empty).</returns>
    public async Task<AuditArchive> KeepTrailOfAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var key = await keys.GetPlatformKeyAsync(cancellationToken);
        CreatePrivateFolder(Folder);
        var file = Path.Combine(Folder, string.Create(CultureInfo.InvariantCulture, $"{organization.Code.ToLowerInvariant()}-deleted-{time.GetUtcNow():yyyyMMdd-HHmmss}-{organization.Id:N}.jsonl.odc"));
        var temporary = file + ".tmp";
        await using var connection = new NpgsqlConnection(databases.OwnerConnectionStringOf(organization));
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);
        try
        {
            var (count, hash) = await ExportAsync(connection, transaction, temporary, key, null, cancellationToken);
            if (count == 0)
            {
                File.Delete(temporary);
                return new AuditArchive(null, 0, null);
            }

            var (read, readHash) = await DigestAsync(temporary, key, cancellationToken);
            if (read != count || !readHash.SequenceEqual(hash))
            {
                throw new InvalidOperationException("The audit archive does not read back as written; the organization's database is kept.");
            }

            File.Move(temporary, file);
            return new AuditArchive(file, count, Convert.ToHexStringLower(hash));
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    /// <summary>
    /// Reads the entries of an archive (one JSON object each).
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="file">The archive: a path, or a file name in <see cref="Folder"/> (as the audit entries name it).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries.</returns>
    public async IAsyncEnumerable<string> ReadAsync(Organization? organization, string file, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!File.Exists(file) && Path.GetFileName(file) == file)
        {
            file = Path.Combine(Folder, file);
        }

        var key = organization is null ? await keys.GetPlatformKeyAsync(cancellationToken) : keys.Of(organization);
        await foreach (var line in ReadAsync(file, key, cancellationToken))
        {
            yield return line;
        }
    }

    /// <summary>
    /// Reads the entries of an archive with its key.
    /// </summary>
    /// <param name="file">The archive.</param>
    /// <param name="key">The trail's key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries.</returns>
    internal static async IAsyncEnumerable<string> ReadAsync(string file, byte[] key, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var content = EncryptedFile.Read(File.OpenRead(file), key, Binding);
        using var reader = new StreamReader(content, Encoding.UTF8);
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            yield return line;
        }
    }

    /// <summary>
    /// Archives the entries of the trail of a database older than a moment.
    /// </summary>
    /// <param name="connectionString">The connection (the master's account, an organization's owner).</param>
    /// <param name="key">The trail's key.</param>
    /// <param name="trail">The trail's name in the file name.</param>
    /// <param name="folder">Where the archive goes.</param>
    /// <param name="before">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The archive.</returns>
    internal async Task<AuditArchive> ArchiveAsync(string connectionString, byte[] key, string trail, string folder, DateTimeOffset before, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (before > new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero))
        {
            throw new ArgumentOutOfRangeException(nameof(before), before, "Only entries older than today are archived: today's trail is still being written.");
        }

        CreatePrivateFolder(folder);
        var file = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"{trail}-before-{before.UtcDateTime:yyyyMMdd}-{now:yyyyMMdd-HHmmss}.jsonl.odc"));
        var temporary = file + ".tmp";
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var moved = false;
        var committing = false;
        try
        {
            var (count, hash) = await ExportAsync(connection, transaction, temporary, key, before, cancellationToken);
            if (count == 0)
            {
                File.Delete(temporary);
                return new AuditArchive(null, 0, null);
            }

            // Read back before anything is deleted: a key that does not open it or a short file stops here.
            var (read, readHash) = await DigestAsync(temporary, key, cancellationToken);
            if (read != count || !readHash.SequenceEqual(hash))
            {
                throw new InvalidOperationException("The audit archive does not read back as written; nothing was deleted.");
            }

            File.Move(temporary, file);
            moved = true;
            var digest = Convert.ToHexStringLower(hash);
            await using (var record = new NpgsqlCommand(
                "INSERT INTO audit_entries (id, occurred_at, action, user_id, user_name, entity_type, entity_id, details, ip_address, changes) VALUES (@id, @now, @action, NULL, @name, 'AuditEntry', @before, @details, NULL, NULL)",
                connection,
                transaction))
            {
                record.Parameters.AddWithValue("id", Guid.CreateVersion7());
                record.Parameters.AddWithValue("now", now);
                record.Parameters.AddWithValue("action", AuditActions.AuditArchived);
                record.Parameters.AddWithValue("name", "audit-archive");
                record.Parameters.AddWithValue("before", before.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                record.Parameters.AddWithValue("details", string.Create(CultureInfo.InvariantCulture, $"{count} entries before {before.ToUniversalTime():O} → {Path.GetFileName(file)}, SHA-256 {digest}"));
                await record.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var remove = new NpgsqlCommand("DELETE FROM audit_entries WHERE occurred_at < @before", connection, transaction))
            {
                remove.Parameters.AddWithValue("before", before);
                var deleted = await remove.ExecuteNonQueryAsync(cancellationToken);
                if (deleted != count)
                {
                    throw new InvalidOperationException($"{deleted} entries would be deleted, {count} were archived; nothing was deleted.");
                }
            }

            committing = true;
            await transaction.CommitAsync(cancellationToken);
            return new AuditArchive(file, count, digest);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }

            // A commit that failed may still have deleted the entries (its answer was lost): then the file is their
            // only copy and stays. Before the commit nothing was deleted, so the file goes.
            if (moved && !committing)
            {
                File.Delete(file);
            }

            throw;
        }
    }

    /// <summary>
    /// Writes the entries older than the moment (every entry without one) into an encrypted file.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction of the archiving.</param>
    /// <param name="file">The file.</param>
    /// <param name="key">The key.</param>
    /// <param name="before">The moment, or <see langword="null"/> for the whole trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of entries and the SHA-256 of the content.</returns>
    private static async Task<(long Count, byte[] Hash)> ExportAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string file, byte[] key, DateTimeOffset? before, CancellationToken cancellationToken)
    {
        await using var target = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        using var writer = EncryptedFile.Write(target, key, Binding);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var command = new NpgsqlCommand("SELECT row_to_json(a)::text FROM audit_entries a WHERE @before IS NULL OR a.occurred_at < @before ORDER BY a.occurred_at, a.id", connection, transaction) { CommandTimeout = CommandTimeoutSeconds };
        command.Parameters.Add(new NpgsqlParameter<DateTimeOffset?>("before", NpgsqlTypes.NpgsqlDbType.TimestampTz) { TypedValue = before });
        long count = 0;
        await using (var rows = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await rows.ReadAsync(cancellationToken))
            {
                var line = Encoding.UTF8.GetBytes(rows.GetString(0) + "\n");
                hash.AppendData(line);
                await writer.WriteAsync(line, cancellationToken);
                count++;
            }
        }

        await writer.CompleteAsync(cancellationToken);
        await target.FlushAsync(cancellationToken);
        return (count, hash.GetHashAndReset());
    }

    /// <summary>
    /// Decrypts a whole archive.
    /// </summary>
    /// <param name="file">The archive.</param>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of entries and the SHA-256 of the content.</returns>
    private static async Task<(long Count, byte[] Hash)> DigestAsync(string file, byte[] key, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long count = 0;
        await foreach (var line in ReadAsync(file, key, cancellationToken))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(line + "\n"));
            count++;
        }

        return (count, hash.GetHashAndReset());
    }

    /// <summary>
    /// Creates a folder only the server's account may enter (<c>0700</c> on Unix; on Windows the folder inherits the
    /// access rules of the backup root, which the operator restricts).
    /// </summary>
    /// <param name="folder">The folder.</param>
    private static void CreatePrivateFolder(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
            return;
        }

        Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>
    /// The connection and the key of a trail.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connection string and the key.</returns>
    private async Task<(string ConnectionString, byte[] Key)> OpenAsync(Organization? organization, CancellationToken cancellationToken)
    {
        if (organization is not null)
        {
            return (databases.OwnerConnectionStringOf(organization), keys.Of(organization));
        }

        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>().Database.GetConnectionString()
            ?? throw new InvalidOperationException("The master database has no connection string.");
        return (master, await keys.GetPlatformKeyAsync(cancellationToken));
    }
}
