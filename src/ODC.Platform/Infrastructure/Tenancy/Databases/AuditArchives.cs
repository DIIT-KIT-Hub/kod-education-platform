using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Auditing;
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
/// and every removal leaves its own entry behind. A trail is archived as its database's owner (an organization's
/// <c>_owner</c>, the master's own account; the application roles may only read and add: review R5-Q05). Before a deleted organization's database is dropped, its whole trail is kept
/// the same way with the platform's key (<see cref="KeepTrailOfAsync"/>, review I8.4): the platform keeps it after the
/// organization's key is gone, and the operator reads it with <c>audit-archive show platform FILE</c>. The operator's
/// earlier archives of that organization are encrypted again with the platform's key at the same time
/// (<see cref="AdoptArchivesOfAsync"/>, review R5-Q01), so they stay readable too; one its key does not read whole is
/// moved aside unchanged instead of failing every attempt of the deletion (reviews R4-V05, R5-V05), and its entries that
/// still read are kept in a partial archive of the platform's (review R4-X07). The deletion of the archived rows
/// goes in batches of <see cref="DeleteBatchSize"/>, each statement with the long limit (review R4-Q02). A trail's chain
/// (<see cref="AuditChain"/>) survives the archive: the trail is verified whole first (a broken one is not archived), the
/// entries go by their links — every link up to the last one whose entry and all before it are older than the moment, so
/// a long transaction's late entry waits for the next archive —, each line of the archive carries its link's number and
/// hash, and an <see cref="AuditCheckpointKind.Archive"/> checkpoint sealing the last archived link, written by the same
/// transaction, is where the verification starts afterwards (the trigger of <c>audit_links</c> lets only that
/// transaction's links up to it go).
/// </summary>
/// <param name="databases">Where the organizations' databases are.</param>
/// <param name="master">The master database's accounts: the platform's trail is archived as its owner (the application
/// role may only read and add, review R5-Q05).</param>
/// <param name="keys">The keys of the files.</param>
/// <param name="scopes">Creates the scope of the master database.</param>
/// <param name="options">The settings (the backup folder).</param>
/// <param name="environment">The host environment (the content root).</param>
/// <param name="time">The clock.</param>
/// <param name="trails">The chains of the trails (none: the trail is archived by the moment alone, a test).</param>
public sealed class AuditArchives(
    OrganizationDatabases databases,
    MasterDatabase master,
    FileKeys keys,
    IServiceScopeFactory scopes,
    IOptions<OrganizationOptions> options,
    IHostEnvironment environment,
    TimeProvider time,
    AuditTrails? trails = null)
{
    /// <summary>
    /// What an archive is bound to (its key opens nothing else).
    /// </summary>
    public const string Binding = "audit-archive.jsonl";

    /// <summary>
    /// The end of the name of an archive.
    /// </summary>
    public const string Extension = ".jsonl.odc";

    /// <summary>
    /// The end of the name of a partial archive (review R4-X07): the entries of a damaged archive of a deleted
    /// organization that still read, encrypted with the platform's key.
    /// </summary>
    public const string PartialExtension = ".partial" + Extension;

    /// <summary>
    /// The mark in the name of the archive of a trail a restore replaced (audit finding DB-04).
    /// </summary>
    public const string ReplacedMark = "-replaced-";

    /// <summary>
    /// The trigger of every audit trail: no update and no truncation, and a deletion only by the table's owner (a member
    /// of the role that owns <c>audit_entries</c>: an organization's <c>_owner</c> role, the master's own account) of rows
    /// older than the moment of an <see cref="AuditActions.AuditArchived"/> entry written by the same transaction. An
    /// archiving entry is an ordinary row anyone who may add to the trail may write, so the entry alone proves nothing
    /// (review R5-Q05): the account that serves an organization's requests may insert one but never deletes a row. The
    /// chain's tables are append-only the same way (<see cref="AuditChain"/>): <c>audit_checkpoints</c> without exception,
    /// <c>audit_links</c> but for the owner's deletion of the links up to an <c>Archive</c> checkpoint written by the same
    /// transaction and of the links it moves into <c>audit_links_quarantine</c> (the operator's acceptance). A link is
    /// added only with the number after the last one (with none left: 1, or the one after an <c>Archive</c> or
    /// <c>Accepted</c> checkpoint), and those two kinds of checkpoint only by the owner's role, so a row the application
    /// role may insert never uses the chain's numbers up (audit finding DB-08). Every function names its schemas
    /// (<c>search_path</c>, DB-14). The migrations write the SQL out as it was when each was made (review R4-Q07); a change here needs a
    /// migration of both databases with the new text (<c>MigrationSourceTests</c> compares the newest one with this constant).
    /// </summary>
    public const string AppendOnlySql =
        """
        CREATE OR REPLACE FUNCTION audit_entries_append_only() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, public, pg_temp AS $$
        BEGIN
            IF TG_OP = 'DELETE'
               -- Only the owner's role deletes: an archiving entry any writer of the trail may insert is no proof.
               AND pg_has_role(current_user, (SELECT relowner FROM pg_class WHERE oid = TG_RELID), 'MEMBER')
               AND EXISTS (
                SELECT 1 FROM public.audit_entries archived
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
        CREATE OR REPLACE FUNCTION audit_links_append_only() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, public, pg_temp AS $$
        BEGIN
            IF TG_OP = 'DELETE'
               AND pg_has_role(current_user, (SELECT relowner FROM pg_class WHERE oid = TG_RELID), 'MEMBER')
               AND (EXISTS (
                    SELECT 1 FROM public.audit_checkpoints archived
                    WHERE archived.kind = 'Archive'
                      AND archived.xmin = pg_current_xact_id()::xid
                      AND OLD.sequence <= archived.sequence)
                OR EXISTS (
                    SELECT 1 FROM public.audit_links_quarantine moved
                    WHERE moved.sequence = OLD.sequence
                      AND moved.entry_id = OLD.entry_id
                      AND moved.hash = OLD.hash
                      AND moved.xmin = pg_current_xact_id()::xid)) THEN
                RETURN OLD;
            END IF;
            RAISE EXCEPTION 'audit_links is append-only' USING ERRCODE = 'insufficient_privilege';
        END
        $$;
        CREATE OR REPLACE FUNCTION audit_links_next_number() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, public, pg_temp AS $$
        DECLARE
            last_number bigint := (SELECT max(sequence) FROM public.audit_links);
        BEGIN
            IF NEW.sequence = last_number + 1
               OR (last_number IS NULL
                   AND (NEW.sequence = 1
                        OR EXISTS (
                            SELECT 1 FROM public.audit_checkpoints boundary
                            WHERE boundary.kind IN ('Archive', 'Accepted')
                              AND boundary.sequence = NEW.sequence - 1))) THEN
                RETURN NEW;
            END IF;
            RAISE EXCEPTION 'audit_links takes only the number after its last one' USING ERRCODE = 'check_violation';
        END
        $$;
        CREATE OR REPLACE FUNCTION audit_checkpoints_append_only() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, public, pg_temp AS $$
        BEGIN
            RAISE EXCEPTION '% is append-only', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
        END
        $$;
        CREATE OR REPLACE FUNCTION audit_checkpoints_boundary() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, public, pg_temp AS $$
        BEGIN
            IF pg_has_role(current_user, (SELECT relowner FROM pg_class WHERE oid = TG_RELID), 'MEMBER') THEN
                RETURN NEW;
            END IF;
            RAISE EXCEPTION 'only the owner of audit_checkpoints writes an Archive or Accepted checkpoint' USING ERRCODE = 'insufficient_privilege';
        END
        $$;
        DROP TRIGGER IF EXISTS audit_links_append_only ON audit_links;
        DROP TRIGGER IF EXISTS audit_links_no_truncate ON audit_links;
        DROP TRIGGER IF EXISTS audit_checkpoints_append_only ON audit_checkpoints;
        DROP TRIGGER IF EXISTS audit_checkpoints_no_truncate ON audit_checkpoints;
        DROP TRIGGER IF EXISTS audit_links_next_number ON audit_links;
        DROP TRIGGER IF EXISTS audit_checkpoints_boundary ON audit_checkpoints;
        DROP TRIGGER IF EXISTS audit_links_quarantine_append_only ON audit_links_quarantine;
        DROP TRIGGER IF EXISTS audit_links_quarantine_no_truncate ON audit_links_quarantine;
        CREATE TRIGGER audit_links_append_only BEFORE UPDATE OR DELETE ON audit_links
            FOR EACH ROW EXECUTE FUNCTION audit_links_append_only();
        CREATE TRIGGER audit_links_no_truncate BEFORE TRUNCATE ON audit_links
            FOR EACH STATEMENT EXECUTE FUNCTION audit_links_append_only();
        CREATE TRIGGER audit_checkpoints_append_only BEFORE UPDATE OR DELETE ON audit_checkpoints
            FOR EACH ROW EXECUTE FUNCTION audit_checkpoints_append_only();
        CREATE TRIGGER audit_checkpoints_no_truncate BEFORE TRUNCATE ON audit_checkpoints
            FOR EACH STATEMENT EXECUTE FUNCTION audit_checkpoints_append_only();
        CREATE TRIGGER audit_links_next_number BEFORE INSERT ON audit_links
            FOR EACH ROW EXECUTE FUNCTION audit_links_next_number();
        CREATE TRIGGER audit_checkpoints_boundary BEFORE INSERT ON audit_checkpoints
            FOR EACH ROW WHEN (NEW.kind IN ('Archive', 'Accepted')) EXECUTE FUNCTION audit_checkpoints_boundary();
        CREATE TRIGGER audit_links_quarantine_append_only BEFORE UPDATE OR DELETE ON audit_links_quarantine
            FOR EACH ROW EXECUTE FUNCTION audit_checkpoints_append_only();
        CREATE TRIGGER audit_links_quarantine_no_truncate BEFORE TRUNCATE ON audit_links_quarantine
            FOR EACH STATEMENT EXECUTE FUNCTION audit_checkpoints_append_only();
        """;

    /// <summary>
    /// The name of the platform's trail in the file names.
    /// </summary>
    public const string PlatformTrail = "platform";

    /// <summary>
    /// The archived entries deleted by one statement.
    /// </summary>
    internal const int DeleteBatchSize = 5000;

    /// <summary>
    /// How long one statement over a trail may take (the reading of a large one row by row, a batch of the deletion).
    /// </summary>
    private const int CommandTimeoutSeconds = 600;

    /// <summary>
    /// Gets the folder of the archives (<c>Organizations:BackupRoot/audit</c>).
    /// </summary>
    public string Folder => FolderOf(options.Value, environment);

    /// <summary>
    /// The folder of the archives under the settings (<c>Organizations:BackupRoot/audit</c>): the platform's key looks
    /// there for archives written with an earlier key (review R5-V07).
    /// </summary>
    /// <param name="options">The settings of organizations.</param>
    /// <param name="environment">The host environment.</param>
    /// <returns>The absolute folder.</returns>
    public static string FolderOf(OrganizationOptions options, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        return Path.Combine(Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.BackupRoot)), "audit");
    }

    /// <summary>
    /// The name of the archive of a deleted organization's trail: one per organization (review R4-V04), named by its code
    /// for the operator and by its identifier, which never changes.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The file name.</returns>
    public static string DeletedArchiveName(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return string.Create(CultureInfo.InvariantCulture, $"{organization.Code.ToLowerInvariant()}-deleted-{organization.Id:N}.jsonl.odc");
    }

    /// <summary>
    /// The identifier of the organization an archive's name gives (the last part before <c>.jsonl.odc</c>: 32 hexadecimal
    /// digits), if it gives one (archives written before review R5-V04 do not).
    /// </summary>
    /// <param name="name">The archive's file name.</param>
    /// <returns>The identifier as 32 lower-case hexadecimal digits, or <see langword="null"/>.</returns>
    public static string? OwnerOf(string name)
    {
        if (!name.EndsWith(Extension, StringComparison.Ordinal) || name.Length < Extension.Length + 33)
        {
            return null;
        }

        var candidate = name[(name.Length - Extension.Length - 32)..^Extension.Length];
        return name[name.Length - Extension.Length - 33] == '-' && candidate.All(char.IsAsciiHexDigitLower) ? candidate : null;
    }

    /// <summary>
    /// Archives the entries of a trail older than a moment.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="before">The moment: entries that occurred before it go (at the latest the start of today, UTC).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The archive (no file when nothing was that old).</returns>
    public async Task<AuditArchive> ArchiveAsync(Organization? organization, DateTimeOffset before, CancellationToken cancellationToken)
    {
        // Under the lock the deletion of the organization takes too (review R5-V04): an archive is never written while the
        // deletion gives the earlier ones to the platform, and one that waited finds the organization being deleted.
        await using var archiving = await LockTrailAsync(organization?.Id, Timeout.InfiniteTimeSpan, cancellationToken);
        if (organization is not null && !await IsOpenAsync(organization.Id, cancellationToken))
        {
            throw new InvalidOperationException($"The organization {organization.Code} is being deleted or gone: its deletion keeps its whole trail.");
        }

        var (connectionString, key) = await OpenAsync(organization, cancellationToken);
        return await ArchiveAsync(connectionString, key, organization?.Code.ToLowerInvariant() ?? PlatformTrail, organization?.Id, Folder, before, archiving, cancellationToken);
    }

    /// <summary>
    /// Takes the lock of a trail's archives (a PostgreSQL advisory lock of the master database on a connection of its
    /// own): the operator's <c>audit-archive</c> and the deletion of the organization hold it,
    /// so an archive is never written under a deletion that exports the trail and gives the earlier archives to the
    /// platform (review R5-V04). The operator's command waits for it as long as it takes; a deletion says how long
    /// (review R4-W05: archiving a large trail may take hours, and the background work must go on with everything else).
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="wait">How long to wait while another holds it (<see cref="TimeSpan.Zero"/>: not at all,
    /// <see cref="Timeout.InfiniteTimeSpan"/>: until it is free).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lock (disposing it lets it go), or <see langword="null"/> when another one held it all the while.</returns>
    public Task<MasterLock?> LockTrailAsync(Guid? organization, TimeSpan wait, CancellationToken cancellationToken)
        => MasterLocks.TakeAsync(master.OwnerConnectionString, MasterLocks.ArchivesOf(organization), wait, cancellationToken);

    /// <summary>
    /// Keeps the whole audit trail of an organization that is being deleted, before its database is dropped: every entry
    /// into an archive encrypted with the platform's key (the organization's key goes with it), read back and compared.
    /// Nothing is deleted from the trail: the database goes as a whole. The archive has one name per organization
    /// (<see cref="DeletedArchiveName"/>), so a deletion tried again reuses it when its content is the same or replaces it
    /// (review R4-V04) instead of writing another one; one that no longer reads whole is replaced (review R4-W03). The
    /// organization's lifecycle lock is confirmed before the archive is put in place (review R5-W02).
    /// </summary>
    /// <param name="organization">The organization (its database still exists).</param>
    /// <param name="held">The organization's lifecycle lock the caller holds (null: a test without one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The archive (no file when the trail was empty).</returns>
    public async Task<AuditArchive> KeepTrailOfAsync(Organization organization, MasterLock? held, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var key = await keys.GetPlatformKeyAsync(cancellationToken);
        DurableMoves.CreatePrivateFolder(Folder);
        return await KeepTrailAsync(databases.OwnerConnectionStringOf(organization), key, Path.Combine(Folder, DeletedArchiveName(organization)), held, cancellationToken);
    }

    /// <summary>
    /// Gives the operator's archives of an organization's trail to the platform before the organization is deleted
    /// (review R5-Q01): every <c>…-before-…</c> archive the organization's key opens — named by its identifier, or written
    /// before archives were (review R5-V04: under any code the organization ever had, <see cref="ArchivesPossiblyOf"/>) —
    /// is encrypted again with the platform's key, read back and compared, and replaces the original under the same name
    /// (the archiving entries of the trail, kept by <see cref="KeepTrailOfAsync"/>, name it). The organization's key goes
    /// with its registry row; the platform's key keeps every archive readable (<c>audit-archive show platform FILE</c>).
    /// An archive the key does not open — another organization's, or one given to the platform already — stays as it is,
    /// so a deletion that is finished again does the same. An archive of this organization's that its key does not read
    /// whole — truncated or damaged on the disk: the key opens its first chunk but not the rest, or the name carries the
    /// organization's identifier and neither its key nor the platform's opens it — could never be given to the platform,
    /// and failing on it failed every attempt of the deletion for ever (reviews R4-V05, R5-V05): it is reported to
    /// <paramref name="damaged"/> (which audits it) and then moved aside unchanged as <c>….damaged</c>, still encrypted
    /// with the organization's key, which goes with the deletion. What still reads of it is not lost with that key (review
    /// R4-X07): the whole entries of its intact chunks are encrypted with the platform's key as a partial archive beside it
    /// (<see cref="PartialExtension"/>), named with their number in the report. Only this server's folder is seen: with several servers the
    /// backup root must be shared storage (<see cref="OrganizationOptions.BackupRootShared"/>). The caller holds the lock
    /// of the trail's archives (<see cref="LockTrailAsync"/>).
    /// </summary>
    /// <param name="organization">The organization being deleted (its key is still in the registry).</param>
    /// <param name="damaged">Records a damaged archive before it is moved aside.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many archives were encrypted again.</returns>
    public async Task<int> AdoptArchivesOfAsync(Organization organization, Func<DamagedArchive, Task> damaged, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (!Directory.Exists(Folder))
        {
            return 0;
        }

        return await AdoptArchivesAsync(Folder, organization.Id, keys.RingOf(organization), await keys.GetPlatformRingAsync(cancellationToken), damaged, cancellationToken);
    }

    /// <summary>
    /// Reads the entries of an archive (one JSON object each). An organization's archive is read with its key, or with
    /// the platform's when it was given to the platform (<see cref="AdoptArchivesOfAsync"/>); the archives of a deleted
    /// organization are the platform's.
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="file">The archive: a path, or a file name in <see cref="Folder"/> (as the audit entries name it).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries.</returns>
    public IAsyncEnumerable<string> ReadAsync(Organization? organization, string file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        return ReadArchiveAsync(organization, !File.Exists(file) && Path.GetFileName(file) == file ? Path.Combine(Folder, file) : file, cancellationToken);
    }

    /// <summary>
    /// Exports the whole trail of a database into an archive of a fixed name (review R4-V04): the export is written beside
    /// it and read back; an archive already there with the same entries — an earlier attempt of the same deletion — is kept
    /// as it is and reported as reused, any other is replaced. One the key opens but does not read to its end (an
    /// earlier attempt's export cut off or damaged on the disk) is no longer the end of every attempt (review R4-W03): it is
    /// replaced like any other and reported, so the caller audits it.
    /// </summary>
    /// <param name="connectionString">The connection (the organization's owner).</param>
    /// <param name="key">The key of the archive (the platform's).</param>
    /// <param name="file">The archive.</param>
    /// <param name="held">The lock confirmed before the archive is put in place (null: none).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="checkpoints">Whether the checkpoints of the chain follow the entries.</param>
    /// <returns>The archive (no file when the trail was empty).</returns>
    internal static async Task<AuditArchive> KeepTrailAsync(string connectionString, byte[] key, string file, MasterLock? held, CancellationToken cancellationToken, bool checkpoints = false)
    {
        var temporary = file + ".tmp";
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);
        try
        {
            if (File.Exists(temporary))
            {
                // Left by an attempt that stopped halfway.
                File.Delete(temporary);
            }

            var (count, hash) = await ExportAsync(connection, transaction, temporary, key, null, null, checkpoints, cancellationToken);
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

            var digest = Convert.ToHexStringLower(hash);
            var damaged = false;
            if (File.Exists(file) && await OpensWithAsync(file, key, cancellationToken))
            {
                try
                {
                    var (kept, keptHash) = await DigestAsync(file, key, cancellationToken);
                    if (kept == count && keptHash.SequenceEqual(hash))
                    {
                        // The attempt that wrote it may have ended between the rename and the folder's synchronization.
                        DurableMoves.Sync(Path.GetDirectoryName(Path.GetFullPath(file))!);
                        return new AuditArchive(file, count, digest, Reused: true);
                    }
                }
                catch (Exception exception) when (exception is CryptographicException or EndOfStreamException or InvalidDataException)
                {
                    // Its first chunk opens, a later one fails or is missing: an earlier attempt's export cut off on the
                    // disk (review R4-W03). The database still holds the whole trail, so the fresh export replaces it.
                    damaged = true;
                }
            }

            // The folder's new entry is on the disk before the deletion goes on (review R5-V06), and only while the
            // deletion's lock is still held (review R5-W02).
            if (held is not null)
            {
                await held.EnsureHeldAsync(cancellationToken);
            }

            DurableMoves.MoveFile(temporary, file, overwrite: true);
            return new AuditArchive(file, count, digest, ReplacedDamaged: damaged);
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
    /// Gives the archives of an organization in a folder to another key (<see cref="AdoptArchivesOfAsync"/>): every one
    /// its key opens is encrypted again; a damaged one is reported and moved aside unchanged, its readable entries kept in
    /// a partial archive.
    /// </summary>
    /// <param name="folder">The folder of the archives.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="own">Its keys.</param>
    /// <param name="platform">The platform's keys (the current one encrypts).</param>
    /// <param name="damaged">Records a damaged archive before it is moved aside.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many archives were encrypted again.</returns>
    internal static async Task<int> AdoptArchivesAsync(string folder, Guid organization, FileKeyRing own, FileKeyRing platform, Func<DamagedArchive, Task> damaged, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(damaged);
        var id = organization.ToString("N", CultureInfo.InvariantCulture);
        var adopted = 0;
        foreach (var file in ArchivesPossiblyOf(folder, organization))
        {
            switch (await ReEncryptAsync(file, own, platform.Current, cancellationToken))
            {
                case ArchiveAdoption.Adopted:
                    adopted++;
                    break;

                case ArchiveAdoption.Damaged:
                    await SetAsideAsync(file, "its key opens it but does not read it to the end (truncated or damaged)", await RescueAsync(file, own, platform.Current, cancellationToken), damaged);
                    break;

                // Named as this organization's, yet neither its key nor the platform's opens even its beginning.
                case ArchiveAdoption.NotOpened when OwnerOf(Path.GetFileName(file)) == id && !await OpensWithAsync(file, platform, cancellationToken):
                    await SetAsideAsync(file, "neither the organization's key nor the platform's opens it (damaged at its beginning)", await RescueAsync(file, own, platform.Current, cancellationToken), damaged);
                    break;
            }
        }

        // Every name the folder got is on the disk before the organization's key goes, also one an earlier attempt gave
        // and did not live to synchronize (review R5-Y07).
        DurableMoves.Sync(folder);
        return adopted;
    }

    /// <summary>
    /// The operator's archives in a folder that may be an organization's (review R5-V04): every <c>…-before-…</c> archive
    /// named by that organization's identifier, and every older one named by no identifier, whatever its code — the
    /// organization's code changes when its root unit is renamed, so the name decides nothing; its key, which never
    /// changes, tells its own archives from the others (<see cref="ReEncryptAsync"/>: the platform's archives and those of
    /// other organizations are not opened by it). Archives named by another organization's identifier and partial ones (the
    /// platform's already) are left out.
    /// </summary>
    /// <param name="folder">The folder of the archives.</param>
    /// <param name="organization">The organization.</param>
    /// <returns>The archives to try, in name order.</returns>
    internal static List<string> ArchivesPossiblyOf(string folder, Guid organization)
    {
        var id = organization.ToString("N", CultureInfo.InvariantCulture);
        var files = Directory.EnumerateFiles(folder, "*-before-*.jsonl.odc")
            .Where(static file => !file.EndsWith(PartialExtension, StringComparison.Ordinal))
            .Where(file => OwnerOf(Path.GetFileName(file)) is not { } owner || string.Equals(owner, id, StringComparison.Ordinal));
        return [.. files.Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Reads the entries of an archive with its key.
    /// </summary>
    /// <param name="file">The archive.</param>
    /// <param name="key">The trail's keys.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries.</returns>
    internal static async IAsyncEnumerable<string> ReadAsync(string file, FileKeyRing key, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Opened apart, so the file is closed even when the decryptor fails on its header (a damaged archive is moved aside next).
        await using var opened = File.OpenRead(file);
        await using var content = EncryptedFile.Read(opened, key, Binding);
        using var reader = new StreamReader(content, Encoding.UTF8);
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            yield return line;
        }
    }

    /// <summary>
    /// Encrypts an archive again with another key: the copy is written beside it, read back and compared with the
    /// original's entries, then replaces it.
    /// </summary>
    /// <param name="file">The archive.</param>
    /// <param name="from">The keys it should open with.</param>
    /// <param name="to">The new key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it was encrypted again, or is left as it is because <paramref name="from"/> does not open it or
    /// does not read it to the end (damaged: the copy is never written).</returns>
    internal static async Task<ArchiveAdoption> ReEncryptAsync(string file, FileKeyRing from, byte[] to, CancellationToken cancellationToken)
    {
        if (!await OpensWithAsync(file, from, cancellationToken))
        {
            return ArchiveAdoption.NotOpened;
        }

        long count;
        byte[] hash;
        try
        {
            (count, hash) = await DigestAsync(file, from, cancellationToken);
        }
        catch (Exception exception) when (exception is CryptographicException or EndOfStreamException or InvalidDataException)
        {
            // A chunk after the first fails its authentication, or the file ends before its last chunk (reviews R4-V05,
            // R5-V05).
            return ArchiveAdoption.Damaged;
        }

        var temporary = file + ".tmp";
        try
        {
            await using (var target = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                using var writer = EncryptedFile.Write(target, to, Binding);
                await using var opened = File.OpenRead(file);
                await using var content = EncryptedFile.Read(opened, from, Binding);
                var buffer = new byte[EncryptedFile.ChunkSize];
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await writer.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }

                await writer.CompleteAsync(cancellationToken);
                await target.FlushAsync(cancellationToken);

                // On the disk before the rows it holds are deleted or the original is replaced (sixth review round, like the backups):
                // a crash after the database's commit must not lose entries that only the operating system's cache held.
                target.Flush(flushToDisk: true);
            }

            var (copied, copyHash) = await DigestAsync(temporary, to, cancellationToken);
            if (copied != count || !copyHash.SequenceEqual(hash))
            {
                throw new InvalidOperationException($"The audit archive {Path.GetFileName(file)} does not read back as written with its new key; the original is kept.");
            }

            // The folder's new entry is on the disk before the deletion goes on (review R5-V06).
            DurableMoves.MoveFile(temporary, file, overwrite: true);
            return ArchiveAdoption.Adopted;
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
    /// Archives the entries of the trail of a database older than a moment.
    /// </summary>
    /// <param name="connectionString">The connection (the master's account, an organization's owner).</param>
    /// <param name="key">The trail's key.</param>
    /// <param name="trail">The trail's name in the file name.</param>
    /// <param name="folder">Where the archive goes.</param>
    /// <param name="before">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The archive.</returns>
    internal Task<AuditArchive> ArchiveAsync(string connectionString, byte[] key, string trail, string folder, DateTimeOffset before, CancellationToken cancellationToken)
        => ArchiveAsync(connectionString, key, trail, null, folder, before, null, cancellationToken);

    /// <summary>
    /// Archives the entries of the trail of a database older than a moment, naming the organization in the file name.
    /// </summary>
    /// <param name="connectionString">The connection (the master's account, an organization's owner).</param>
    /// <param name="key">The trail's key.</param>
    /// <param name="trail">The trail's name in the file name.</param>
    /// <param name="owner">The organization whose trail it is (its identifier ends the file name, review R5-V04), or
    /// <see langword="null"/> for the platform's.</param>
    /// <param name="folder">Where the archive goes.</param>
    /// <param name="before">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The archive.</returns>
    internal Task<AuditArchive> ArchiveAsync(string connectionString, byte[] key, string trail, Guid? owner, string folder, DateTimeOffset before, CancellationToken cancellationToken)
        => ArchiveAsync(connectionString, key, trail, owner, folder, before, null, cancellationToken);

    /// <summary>
    /// Archives the entries of the trail of a database older than a moment under the lock of the trail's archives, which
    /// is confirmed before the archive is put in place and again before the deletion of the rows is committed (review
    /// R5-W02): a lock whose session ended let a deletion of the organization in, and the archive must not race it.
    /// </summary>
    /// <param name="connectionString">The connection (the master's account, an organization's owner).</param>
    /// <param name="key">The trail's key.</param>
    /// <param name="trail">The trail's name in the file name.</param>
    /// <param name="owner">The organization whose trail it is, or <see langword="null"/> for the platform's.</param>
    /// <param name="folder">Where the archive goes.</param>
    /// <param name="before">The moment.</param>
    /// <param name="held">The lock of the trail's archives (null: none, a test).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The archive.</returns>
    internal async Task<AuditArchive> ArchiveAsync(string connectionString, byte[] key, string trail, Guid? owner, string folder, DateTimeOffset before, MasterLock? held, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (before > new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero))
        {
            throw new ArgumentOutOfRangeException(nameof(before), before, "Only entries older than today are archived: today's trail is still being written.");
        }

        // The chain is verified whole (and begun) before anything is exported: a broken trail is not archived.
        var chainTrail = AuditChain.TrailOf(owner);
        var chainKey = trails is null ? null : await trails.PrepareArchiveAsync(connectionString, chainTrail, cancellationToken);
        DurableMoves.CreatePrivateFolder(folder);
        var file = Path.Combine(folder, owner is { } id
            ? string.Create(CultureInfo.InvariantCulture, $"{trail}-before-{before.UtcDateTime:yyyyMMdd}-{now:yyyyMMdd-HHmmss}-{id:N}.jsonl.odc")
            : string.Create(CultureInfo.InvariantCulture, $"{trail}-before-{before.UtcDateTime:yyyyMMdd}-{now:yyyyMMdd-HHmmss}.jsonl.odc"));
        var temporary = file + ".tmp";
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var moving = false;
        var committing = false;
        AuditCheckpoint? checkpoint = null;
        try
        {
            (long Sequence, byte[] Hash)? cut = chainKey is null ? null : await CutAsync(connection, transaction, before, cancellationToken);
            var hold = chainKey is null ? null : await FindHoldAsync(connection, transaction, before, cancellationToken);
            if (chainKey is not null && cut is null)
            {
                return new AuditArchive(null, 0, null, HeldBy: hold);
            }

            var (count, hash) = await ExportAsync(connection, transaction, temporary, key, before, cut?.Sequence, checkpoints: false, cancellationToken);
            if (count == 0)
            {
                File.Delete(temporary);
                return new AuditArchive(null, 0, null, HeldBy: hold);
            }

            // Read back before anything is deleted: a key that does not open it or a short file stops here.
            var (read, readHash) = await DigestAsync(temporary, key, cancellationToken);
            if (read != count || !readHash.SequenceEqual(hash))
            {
                throw new InvalidOperationException("The audit archive does not read back as written; nothing was deleted.");
            }

            if (held is not null)
            {
                await held.EnsureHeldAsync(cancellationToken);
            }

            moving = true;
            DurableMoves.MoveFile(temporary, file);
            var digest = Convert.ToHexStringLower(hash);
            var recordId = Guid.CreateVersion7();
            await using (var record = new NpgsqlCommand(
                "INSERT INTO audit_entries (id, occurred_at, action, user_id, user_name, entity_type, entity_id, details, ip_address, changes) VALUES (@id, @now, @action, NULL, @name, 'AuditEntry', @before, @details, NULL, NULL)",
                connection,
                transaction))
            {
                record.Parameters.AddWithValue("id", recordId);
                record.Parameters.AddWithValue("now", now);
                record.Parameters.AddWithValue("action", AuditActions.AuditArchived);
                record.Parameters.AddWithValue("name", "audit-archive");
                record.Parameters.AddWithValue("before", before.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                record.Parameters.AddWithValue("details", string.Create(CultureInfo.InvariantCulture, $"{count} entries before {before.ToUniversalTime():O} → {Path.GetFileName(file)}, SHA-256 {digest}"));
                await record.ExecuteNonQueryAsync(cancellationToken);
            }

            // In batches, each with the long limit (review R4-Q02): one statement over a large trail ran past the usual 30 s.
            // Every batch is of this transaction, so the trigger lets each through by the archiving entry written above.
            long deleted;
            if (chainKey is not null && cut is { } last)
            {
                // The checkpoint first: the trigger of audit_links lets this transaction's links up to it go.
                checkpoint = await AuditChain.WriteCheckpointAsync(connection, transaction, chainKey, chainTrail, AuditCheckpointKind.Archive, last.Sequence, last.Hash, now, cancellationToken);
                deleted = await DeleteChainedAsync(connection, transaction, last.Sequence, cancellationToken);
                await AuditChain.AppendAsync(connection, transaction, chainKey, chainTrail, [recordId], cancellationToken);
            }
            else
            {
                deleted = await DeleteArchivedAsync(connection, transaction, before, cancellationToken);
            }

            if (deleted != count)
            {
                throw new InvalidOperationException($"{deleted} entries would be deleted, {count} were archived; nothing was deleted.");
            }

            // The rows go only while the lock is still this archiving's (review R5-W02).
            if (held is not null)
            {
                await held.EnsureHeldAsync(cancellationToken);
            }

            committing = true;
            await transaction.CommitAsync(cancellationToken);
            if (checkpoint is not null)
            {
                trails!.Anchor(chainTrail, checkpoint);
            }

            return new AuditArchive(file, count, digest, HeldBy: hold);
        }
        catch
        {
            // The files first: a rollback on a connection that broke fails too, and must not leave them behind. The
            // archive has its name also when only the synchronization of its folder failed after the rename.
            var moved = moving && !File.Exists(temporary);
            File.Delete(temporary);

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
    /// Keeps the whole audit trail of an organization whose database a restore is about to replace (audit finding DB-04):
    /// every entry with its link and then every checkpoint, into an archive of its own encrypted with the platform's key
    /// (the organization's administrators and its key have no part in it), read back and compared.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="connectionString">The connection to its database (the owner's).</param>
    /// <param name="held">The organization's lifecycle lock the caller holds (null: a test without one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The archive (no file when the trail was empty; its count includes the checkpoints).</returns>
    internal async Task<AuditArchive> KeepReplacedTrailAsync(Organization organization, string connectionString, MasterLock? held, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var key = await keys.GetPlatformKeyAsync(cancellationToken);
        DurableMoves.CreatePrivateFolder(Folder);
        var name = string.Create(CultureInfo.InvariantCulture, $"{organization.Code.ToLowerInvariant()}{ReplacedMark}{time.GetUtcNow():yyyyMMdd-HHmmss}-{organization.Id:N}{Extension}");
        return await KeepTrailAsync(connectionString, key, Path.Combine(Folder, name), held, cancellationToken, checkpoints: true);
    }

    /// <summary>
    /// The last link an archive by a moment takes: the one before the first link whose entry is not older than the moment
    /// (else the last link), with its hash; none when no such link is left.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction of the archiving.</param>
    /// <param name="before">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The link's number and hash, or <see langword="null"/>.</returns>
    private static async Task<(long Sequence, byte[] Hash)?> CutAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, DateTimeOffset before, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT l.sequence, l.hash FROM audit_links l
            WHERE l.sequence = coalesce(
                (SELECT min(k.sequence) FROM audit_links k JOIN audit_entries a ON a.id = k.entry_id WHERE a.occurred_at >= @before) - 1,
                (SELECT max(k.sequence) FROM audit_links k))
            """,
            connection,
            transaction)
        {
            CommandTimeout = CommandTimeoutSeconds,
        };
        command.Parameters.AddWithValue("before", before);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? (reader.GetInt64(0), reader.GetFieldValue<byte[]>(1)) : null;
    }

    /// <summary>
    /// The entry whose date keeps older ones, linked after it, out of an archive by a moment (review R5-C07: the operator was
    /// only told that no entry was that old).
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction of the archiving.</param>
    /// <param name="before">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entry and how many it keeps, or <see langword="null"/> when none older stands after it.</returns>
    private static async Task<AuditArchiveHold?> FindHoldAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, DateTimeOffset before, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            WITH hold AS (
                SELECT a.id, a.occurred_at, l.sequence FROM audit_links l JOIN audit_entries a ON a.id = l.entry_id
                WHERE a.occurred_at >= @before ORDER BY l.sequence LIMIT 1)
            SELECT h.id, h.occurred_at, h.sequence, k.kept
            FROM hold h
            CROSS JOIN LATERAL (
                SELECT count(*) AS kept FROM audit_links l JOIN audit_entries a ON a.id = l.entry_id
                WHERE a.occurred_at < @before AND l.sequence > h.sequence) k
            WHERE k.kept > 0
            """,
            connection,
            transaction)
        {
            CommandTimeout = CommandTimeoutSeconds,
        };
        command.Parameters.AddWithValue("before", before);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new AuditArchiveHold(reader.GetGuid(0), reader.GetFieldValue<DateTimeOffset>(1), reader.GetInt64(2), reader.GetInt64(3))
            : null;
    }

    /// <summary>
    /// Deletes the archived links and their entries in batches of <see cref="DeleteBatchSize"/>, inside the archiving's
    /// transaction (the triggers admit them by its checkpoint and its archiving entry), each statement with the long limit.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction of the archiving.</param>
    /// <param name="cut">The last archived link.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries deleted.</returns>
    private static async Task<long> DeleteChainedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, long cut, CancellationToken cancellationToken)
    {
        long deleted = 0;
        await using var remove = new NpgsqlCommand(
            """
            WITH batch AS (SELECT sequence FROM audit_links WHERE sequence <= @cut ORDER BY sequence LIMIT @batch),
                 gone AS (DELETE FROM audit_links l USING batch b WHERE l.sequence = b.sequence RETURNING l.entry_id)
            DELETE FROM audit_entries a USING gone g WHERE a.id = g.entry_id
            """,
            connection,
            transaction)
        {
            CommandTimeout = CommandTimeoutSeconds,
        };
        remove.Parameters.AddWithValue("cut", cut);
        remove.Parameters.AddWithValue("batch", DeleteBatchSize);
        while (true)
        {
            var batch = await remove.ExecuteNonQueryAsync(cancellationToken);
            deleted += batch;
            if (batch < DeleteBatchSize)
            {
                return deleted;
            }
        }
    }

    /// <summary>
    /// Deletes the archived entries in batches of <see cref="DeleteBatchSize"/>, inside the archiving's transaction (the
    /// append-only trigger admits them by its archiving entry), each statement with the long limit.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="transaction">The transaction of the archiving.</param>
    /// <param name="before">The moment.</param>
    /// <param name="cancellationToken">The cancellation token (between and within the batches: the whole archiving is
    /// rolled back).</param>
    /// <returns>The entries deleted.</returns>
    private static async Task<long> DeleteArchivedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, DateTimeOffset before, CancellationToken cancellationToken)
    {
        // The subquery locks and skips nothing and orders the rows wholly, so it names the same rows however often a plan
        // reads it: the batch is never larger (unlike a queue's SKIP LOCKED, review R4-A03).
        long deleted = 0;
        await using var remove = new NpgsqlCommand(
            "DELETE FROM audit_entries WHERE id IN (SELECT id FROM audit_entries WHERE occurred_at < @before ORDER BY occurred_at, id LIMIT @batch)",
            connection,
            transaction)
        {
            CommandTimeout = CommandTimeoutSeconds,
        };
        remove.Parameters.AddWithValue("before", before);
        remove.Parameters.AddWithValue("batch", DeleteBatchSize);
        while (true)
        {
            var batch = await remove.ExecuteNonQueryAsync(cancellationToken);
            deleted += batch;
            if (batch < DeleteBatchSize)
            {
                return deleted;
            }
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
    /// <param name="cut">The last link of the archive when the trail is chained (its entries go by their links, in their
    /// order), else <see langword="null"/>.</param>
    /// <param name="checkpoints">Whether the checkpoints of the chain follow, a line each.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of lines and the SHA-256 of the content.</returns>
    private static async Task<(long Count, byte[] Hash)> ExportAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string file, byte[] key, DateTimeOffset? before, long? cut, bool checkpoints, CancellationToken cancellationToken)
    {
        await using var target = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        using var writer = EncryptedFile.Write(target, key, Binding);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        // Every line of a chained entry carries its link (number and hash), so the chain can be followed in the archive too.
        await using var command = new NpgsqlCommand(
            """
            SELECT CASE WHEN l.sequence IS NULL THEN row_to_json(a)::text
                        ELSE left(row_to_json(a)::text, -1) || ',"chain_sequence":' || l.sequence || ',"chain_hash":"' || encode(l.hash, 'hex') || '"}' END
            FROM audit_entries a LEFT JOIN audit_links l ON l.entry_id = a.id
            WHERE CASE WHEN @cut IS NULL THEN @before IS NULL OR a.occurred_at < @before ELSE l.sequence <= @cut END
            ORDER BY CASE WHEN @cut IS NULL THEN 0 ELSE l.sequence END, a.occurred_at, a.id
            """,
            connection,
            transaction)
        {
            CommandTimeout = CommandTimeoutSeconds,
        };
        command.Parameters.Add(new NpgsqlParameter<DateTimeOffset?>("before", NpgsqlTypes.NpgsqlDbType.TimestampTz) { TypedValue = before });
        command.Parameters.Add(new NpgsqlParameter<long?>("cut", NpgsqlTypes.NpgsqlDbType.Bigint) { TypedValue = cut });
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

        if (checkpoints)
        {
            foreach (var checkpoint in await AuditChain.ReadCheckpointsAsync(connection, transaction, null, cancellationToken))
            {
                var line = Encoding.UTF8.GetBytes($"{{\"audit_checkpoint\":{AuditAnchors.Format(checkpoint)}}}\n");
                hash.AppendData(line);
                await writer.WriteAsync(line, cancellationToken);
                count++;
            }
        }

        await writer.CompleteAsync(cancellationToken);
        await target.FlushAsync(cancellationToken);

        // On the disk before the rows it holds are deleted or the original is replaced (sixth review round, like the backups):
        // a crash after the database's commit must not lose entries that only the operating system's cache held.
        target.Flush(flushToDisk: true);
        return (count, hash.GetHashAndReset());
    }

    /// <summary>
    /// Decrypts a whole archive.
    /// </summary>
    /// <param name="file">The archive.</param>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of entries and the SHA-256 of the content.</returns>
    private static async Task<(long Count, byte[] Hash)> DigestAsync(string file, FileKeyRing key, CancellationToken cancellationToken)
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
    /// Whether a key opens an archive (its first chunk decrypts and authenticates).
    /// </summary>
    /// <param name="file">The archive.</param>
    /// <param name="key">The keys to try.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when it opens.</returns>
    private static async Task<bool> OpensWithAsync(string file, FileKeyRing key, CancellationToken cancellationToken)
    {
        try
        {
            // Opened apart, so the file is closed even when the decryptor fails on its header (a damaged archive is moved aside next).
            await using var opened = File.OpenRead(file);
            await using var content = EncryptedFile.Read(opened, key, Binding);
            await content.ReadExactlyAsync(new byte[1], cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is CryptographicException or EndOfStreamException)
        {
            return false;
        }
    }

    /// <summary>
    /// Keeps what still reads of a damaged archive (review R4-X07): the chunks are authenticated one by one, so one that
    /// fails takes only its own entries — the whole lines of the others are written into a partial archive with the
    /// platform's key (a line a lost chunk cuts is left out, and after a lost chunk the next whole line is the first one
    /// taken), read back and put in place before the damaged one is moved aside.
    /// </summary>
    /// <param name="file">The damaged archive.</param>
    /// <param name="from">The organization's keys.</param>
    /// <param name="to">The platform's key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The partial archive and its entries, or <see langword="null"/> when no entry reads.</returns>
    private static async Task<(string Name, long Count)?> RescueAsync(string file, FileKeyRing from, byte[] to, CancellationToken cancellationToken)
    {
        var target = file[..^Extension.Length] + PartialExtension;
        var temporary = target + ".tmp";
        try
        {
            long count = 0;
            byte[] hash;
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var written = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                using var writer = EncryptedFile.Write(written, to, Binding);
                await foreach (var line in ReadWholeLinesAsync(file, from, cancellationToken))
                {
                    digest.AppendData(line);
                    await writer.WriteAsync(line, cancellationToken);
                    count++;
                }

                await writer.CompleteAsync(cancellationToken);
                written.Flush(flushToDisk: true);
                hash = digest.GetHashAndReset();
            }

            if (count == 0)
            {
                return null;
            }

            var (read, readHash) = await DigestAsync(temporary, to, cancellationToken);
            if (read != count || !readHash.SequenceEqual(hash))
            {
                throw new InvalidOperationException($"The partial audit archive of {Path.GetFileName(file)} does not read back as written; the original is kept.");
            }

            DurableMoves.MoveFile(temporary, target, overwrite: true);
            return (Path.GetFileName(target), count);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>
    /// The whole lines of the chunks of an archive that still decrypt, each with its line end.
    /// </summary>
    /// <param name="file">The archive.</param>
    /// <param name="key">Its key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lines in UTF-8.</returns>
    private static async IAsyncEnumerable<byte[]> ReadWholeLinesAsync(string file, FileKeyRing key, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var opened = File.OpenRead(file);
        if (opened.Length <= EncryptedFile.HeaderSize + EncryptedFile.TagSize)
        {
            yield break;
        }

        await using var content = EncryptedFile.Read(opened, key, Binding);
        var buffer = new byte[EncryptedFile.ChunkSize];
        using var open = new MemoryStream();

        // Whether the open line's beginning is known (not after a chunk that was lost).
        var whole = true;
        for (long start = 0; start < content.Length; start += EncryptedFile.ChunkSize)
        {
            var size = (int)Math.Min(EncryptedFile.ChunkSize, content.Length - start);
            try
            {
                content.Position = start;
                await content.ReadExactlyAsync(buffer.AsMemory(0, size), cancellationToken);
            }
            catch (Exception exception) when (exception is CryptographicException or EndOfStreamException)
            {
                open.SetLength(0);
                whole = false;
                continue;
            }

            var from = 0;
            while (buffer.AsSpan(from, size - from).IndexOf((byte)'\n') is var end and >= 0)
            {
                await open.WriteAsync(buffer.AsMemory(from, end + 1), cancellationToken);
                if (whole)
                {
                    yield return open.ToArray();
                }

                open.SetLength(0);
                whole = true;
                from += end + 1;
            }

            await open.WriteAsync(buffer.AsMemory(from, size - from), cancellationToken);
        }
    }

    /// <summary>
    /// Reports a damaged archive, then moves it aside unchanged under a name no archive has (<c>….damaged</c>), so no
    /// later deletion or listing takes it for an archive again. Reported first: should the move fail, the deletion fails
    /// and its next attempt reports it again, so no damaged archive is set aside unrecorded.
    /// </summary>
    /// <param name="file">The archive.</param>
    /// <param name="error">Why it could not be read.</param>
    /// <param name="rescued">The partial archive of its readable entries, if any were.</param>
    /// <param name="damaged">Records it.</param>
    /// <returns>A task.</returns>
    private static async Task SetAsideAsync(string file, string error, (string Name, long Count)? rescued, Func<DamagedArchive, Task> damaged)
    {
        var target = file + ".damaged";
        for (var copy = 2; File.Exists(target); copy++)
        {
            target = string.Create(CultureInfo.InvariantCulture, $"{file}.{copy}.damaged");
        }

        await damaged(new DamagedArchive(Path.GetFileName(file), Path.GetFileName(target), error, rescued?.Name, rescued?.Count ?? 0));
        DurableMoves.MoveFile(file, target);
    }

    /// <summary>
    /// Reads an archive with the key that opens it (<see cref="ReadAsync(Organization?, string, CancellationToken)"/>).
    /// </summary>
    /// <param name="organization">The organization, or <see langword="null"/> for the platform's trail.</param>
    /// <param name="file">The path of the archive.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries.</returns>
    private async IAsyncEnumerable<string> ReadArchiveAsync(Organization? organization, string file, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var platform = await keys.GetPlatformRingAsync(cancellationToken);
        var key = organization is not null && await OpensWithAsync(file, keys.RingOf(organization), cancellationToken) ? keys.RingOf(organization) : platform;
        await foreach (var line in ReadAsync(file, key, cancellationToken))
        {
            yield return line;
        }
    }

    /// <summary>
    /// Whether an organization is still active or suspended (read from the master database: not being deleted, not gone).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when its trail may be archived.</returns>
    private async Task<bool> IsOpenAsync(Guid organization, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Organizations.AsNoTracking()
            .AnyAsync(o => o.Id == organization && (o.State == OrganizationState.Active || o.State == OrganizationState.Suspended), cancellationToken);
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

        // As the owner of the master: only a member of the role owning audit_entries deletes archived entries (the trigger).
        return (master.OwnerConnectionString, await keys.GetPlatformKeyAsync(cancellationToken));
    }
}
