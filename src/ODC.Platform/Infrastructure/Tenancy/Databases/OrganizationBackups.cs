using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Backups;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): backs up and restores whole organization folders

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// Backs up and restores one organization: its database (<c>pg_dump</c> in the custom format, encrypted with the
/// organization's key: <c>database.dump.odc</c>) and its files (already encrypted: <c>files.zip</c>), with a manifest
/// (<c>manifest.json</c>) and its seal (<c>manifest.mac</c>), in a folder of its own. The folder is one backup or none
/// (audit finding DB-10): it has a random identifier the dump is encrypted for and the seal's key is derived with; the
/// manifest lists the size and the SHA-256 of both files, and the seal — an HMAC with the organization's file key —
/// authenticates the manifest. A dump or files of another backup, a file taken out or added, a changed date are refused
/// before anything is changed. Restoring one organization touches no other. The key stays in the registry of the master
/// database and goes into the manifest as the registry keeps it (encrypted with Data Protection), so a backup opens only
/// with this installation's Data Protection keys (<see cref="PlatformBackups"/> backs them up) — also after the
/// organization's key was changed or the organization deleted. The audit trail a restore replaces is kept first, and the
/// restore recorded in both trails (<see cref="RestoredTrails"/>, audit finding DB-04). A restore
/// writes a durable marker (<see cref="RestoringSuffix"/>, beside the organization's files folder) before the restored database and files take the place of the old ones and removes it once both did (review
/// R5-N08): a process ended in between (a signal, a crash) leaves the marker, and the start, the next backup (review
/// R5-Z01), the next restore and the resumption finish the replacement first
/// (<see cref="SettleInterruptedRestoreAsync"/>), so the organization never serves — and no backup ever holds — a
/// database of one moment with the files of another.
/// </summary>
/// <param name="databases">Where the databases are.</param>
/// <param name="admin">Creates and drops databases.</param>
/// <param name="keys">The keys of the files.</param>
/// <param name="secrets">Decrypts the keys a backup carries.</param>
/// <param name="tools">Runs <c>pg_dump</c> and <c>pg_restore</c>.</param>
/// <param name="trails">Keeps the audit trail a restore replaces and records the restore.</param>
/// <param name="options">The settings (the backup folder).</param>
/// <param name="storage">The storage settings.</param>
/// <param name="environment">The host environment.</param>
/// <param name="scopes">Creates the scope of the master database.</param>
/// <param name="logger">The logger.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="stores">Where the files are (null: the private folder); a restore into an object storage replaces them by
/// <see cref="RestoredObjects"/>.</param>
public sealed partial class OrganizationBackups(
    OrganizationDatabases databases,
    OrganizationDatabaseAdmin admin,
    FileKeys keys,
    OrganizationSecrets secrets,
    PostgresTools tools,
    RestoredTrails trails,
    IOptions<OrganizationOptions> options,
    IOptions<StorageOptions> storage,
    IHostEnvironment environment,
    IServiceScopeFactory scopes,
    ILogger<OrganizationBackups> logger,
    TimeProvider timeProvider,
    BlobStores? stores = null)
{
    /// <summary>
    /// The version of the backup format this version writes and restores.
    /// </summary>
    public const int Format = 3;

    /// <summary>
    /// The encrypted dump in a backup folder.
    /// </summary>
    public const string DumpFile = "database.dump.odc";

    /// <summary>
    /// The files in a backup folder.
    /// </summary>
    public const string FilesFile = "files.zip";

    /// <summary>
    /// The manifest in a backup folder.
    /// </summary>
    public const string ManifestFile = "manifest.json";

    /// <summary>
    /// The seal of the manifest in a backup folder (32 bytes: HMAC-SHA256).
    /// </summary>
    public const string SealFile = "manifest.mac";

    /// <summary>
    /// The suffix of a backup folder being written.
    /// </summary>
    public const string TemporarySuffix = ".tmp";

    /// <summary>
    /// The suffix of the marker of a restore whose replacement is under way (beside the organization's files folder:
    /// <c>orgs/&lt;id&gt;.restoring</c>, review R5-N08).
    /// </summary>
    public const string RestoringSuffix = ".restoring";

    /// <summary>
    /// The suffix of the files folder a backup is restored into before it replaces the organization's one.
    /// </summary>
    private const string RestoreSuffix = ".restore";

    /// <summary>
    /// Leaves the rows of the exports and imports done in the background out of a dump (their files are left out by
    /// <see cref="BackupFolder"/>): a restored organization begins without them, so nothing ordered before the backup is
    /// done after a restore, and no prepared file comes back.
    /// </summary>
    private const string WithoutJobs = "--exclude-table-data=public.background_jobs";

    /// <summary>
    /// The suffix of the replaced files folder while the restored one takes its place.
    /// </summary>
    private const string PreviousSuffix = ".previous";

    /// <summary>
    /// The marker of an organization's restore under way (<see cref="RestoringSuffix"/>).
    /// </summary>
    /// <param name="root">The absolute root of the private files.</param>
    /// <param name="organization">The organization.</param>
    /// <returns>The marker's path.</returns>
    public static string RestoringMarkerOf(string root, Guid organization)
        => StorageOptions.OrganizationFolder(root, organization) + RestoringSuffix;

    /// <summary>
    /// Removes what a restore left beside the files folder of an organization that is deleted: the marker, the staged
    /// files and the replaced ones.
    /// </summary>
    /// <param name="root">The absolute root of the private files.</param>
    /// <param name="organization">The organization.</param>
    public static void ForgetRestoreOf(string root, Guid organization)
    {
        var files = StorageOptions.OrganizationFolder(root, organization);
        foreach (var folder in new[] { files + RestoreSuffix, files + PreviousSuffix })
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        RemoveMarker(files + RestoringSuffix);
    }

    /// <summary>
    /// Backs up an organization into a new folder. Everything is written into <c>&lt;folder&gt;.tmp</c> first and the
    /// folder gets its name only when the backup is complete, so a folder without the suffix is always a whole backup
    /// (a <c>.tmp</c> one is an interrupted backup and may be deleted). The folder gets its name only while the
    /// organization's lifecycle lock is still held (review R5-W02). A restore an ended process left between the database
    /// and the files is finished first, as the next restore does (review R5-Z01): a copy of the restored database with the
    /// old files would look whole. One that cannot be finished fails the backup with the reason.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="scheduled">Whether the schedule makes it: its folder's name says so, and the schedule may delete it later.</param>
    /// <param name="held">The organization's lifecycle lock (null: a test without one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The folder of the backup.</returns>
    public async Task<string> BackupAsync(Organization organization, bool scheduled, MasterLock? held, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        await tools.CheckAsync("pg_dump", cancellationToken);
        await SettleInterruptedRestoreAsync(organization, held, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var folder = Path.Combine(
            Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.Value.BackupRoot)),
            string.Create(CultureInfo.InvariantCulture, $"{organization.Code.ToLowerInvariant()}-{now:yyyyMMdd-HHmmss}{(scheduled ? BackupSchedule.FolderSuffix : string.Empty)}"));
        if (Directory.Exists(folder))
        {
            throw new InvalidOperationException($"The backup folder {folder} exists already.");
        }

        var temporary = folder + TemporarySuffix;
        if (Directory.Exists(temporary))
        {
            Directory.Delete(temporary, recursive: true);
        }

        DurableMoves.CreatePrivateFolder(temporary);
        try
        {
            var id = Guid.NewGuid();
            var key = keys.Of(organization);
            await using (var target = new FileStream(Path.Combine(temporary, DumpFile), FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                await tools.DumpAsync(
                    databases.OwnerConnectionStringOf(organization),
                    organization.Code,
                    [WithoutJobs],
                    dump => EncryptedFile.EncryptAsync(dump, target, key, BackupFolder.DumpBinding(id), cancellationToken),
                    cancellationToken);
                await target.FlushAsync(cancellationToken);
                target.Flush(flushToDisk: true);
            }

            // After the dump: a row of the dump finds its file (review M14).
            if (stores?.Objects is { } objects)
            {
                await BackupFolder.PackObjectsAsync(objects, BlobNames.PrefixOf(organization.Id), Path.Combine(temporary, FilesFile), cancellationToken);
            }
            else
            {
                await BackupFolder.PackAsync(FilesFolder(organization), Path.Combine(temporary, FilesFile), cancellationToken);
            }

            await WriteManifestAsync(
                temporary,
                new BackupManifest(
                    Format,
                    id,
                    organization.Id,
                    organization.Code,
                    organization.Name,
                    organization.DatabaseName,
                    organization.SchemaVersion,
                    now,
                    organization.FileKey,
                    organization.PreviousFileKey,
                    [await BackupFolder.DescribeAsync(temporary, DumpFile, cancellationToken), await BackupFolder.DescribeAsync(temporary, FilesFile, cancellationToken)]),
                key,
                cancellationToken);

            // The folder's entries, then its new name, are on the disk before the backup is reported whole (review
            // R5-V06): a power failure leaves a complete backup or a .tmp folder, never a backup folder missing a file.
            DurableMoves.Sync(temporary);
            await EnsureHeldAsync(held, cancellationToken);
            DurableMoves.MoveFolder(temporary, folder);
            return folder;
        }
        catch
        {
            // Gone when only the synchronization after the rename failed: the backup is whole under its name then, but the
            // disk gave no word that the name survives a power failure, so the command still reports the failure.
            if (Directory.Exists(temporary))
            {
                Directory.Delete(temporary, recursive: true);
            }

            throw;
        }
    }

    /// <summary>
    /// Reads a backup of an organization whole, as a restore does before it changes anything: the seal, every encrypted chunk of
    /// the dump and every entry of the files.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="folder">The backup folder.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">When it is not one whole backup of this organization.</exception>
    public async Task VerifyAsync(Organization organization, string folder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var ring = keys.RingOf(organization);
        await using var backup = await OpenBackup.OpenAsync(folder, organization.Id, organization.Code, manifest => [.. ring.Keys, .. KeysIn(manifest)], cancellationToken);
    }

    /// <summary>
    /// Replaces a suspended organization's database and files with a backup of the same organization. Nothing of the
    /// organization changes until the whole backup was read and checked (every encrypted chunk of the dump, every entry of
    /// the files) and restored beside it: the dump goes into a database of its own (<c>&lt;database&gt;$rst</c>) that is
    /// migrated to the current schema, the files into a folder of their own; only then do both take the place of the old
    /// ones. The audit trail that goes is kept in an archive of the platform's right before that, and the restored database
    /// records the restore (<see cref="RestoredTrails"/>, audit finding DB-04). A failure before that leaves the
    /// organization as it was. The replacement is marked on the disk first and the
    /// mark removed after it (review R5-N08): a replacement the process did not finish is finished by the next start,
    /// restore or resumption (<see cref="SettleInterruptedRestoreAsync"/>). The organization's lifecycle lock is confirmed
    /// before each step that cannot be undone (review R5-W02). A backup whose schema this version does not know is refused
    /// before anything is touched (review R5-B01), and whoever was erased since the backup is erased in the restored
    /// database again before it takes its place (review R5-C03).
    /// </summary>
    /// <param name="organization">The organization: suspended, or active when its database is gone (a lost server: nobody
    /// can work in it, and nobody could suspend it) and <paramref name="withoutTrail"/> says so.</param>
    /// <param name="folder">The backup folder.</param>
    /// <param name="withoutTrail">Whether to go on when the current audit trail cannot be kept (the database is gone or
    /// damaged): the operator's explicit word, recorded in both trails.</param>
    /// <param name="held">The organization's lifecycle lock (null: a test without one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="InvalidOperationException">When the backup is not one whole backup of this organization, or its
    /// current audit trail cannot be kept.</exception>
    public async Task<RestoreOutcome> RestoreAsync(Organization organization, string folder, bool withoutTrail, MasterLock? held, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (!withoutTrail)
        {
            organization.EnsureRestorable();
        }

        var gone = !await admin.DatabaseExistsAsync(organization, cancellationToken) && !await admin.RestoreDatabaseExistsAsync(organization, cancellationToken);
        if (!gone || !organization.IsActive)
        {
            organization.EnsureRestorable();
        }

        await tools.CheckAsync("pg_restore", cancellationToken);

        // An earlier restore the process did not finish is finished first: its staged database and files would be
        // replaced below, and its old data must not be dropped as if it were a leftover. One that left no database at all
        // cannot be finished: this restore puts both in place, so its marker only goes.
        var restored = ObjectsOf(organization);
        if (gone)
        {
            RemoveMarker(RestoringMarkerOf(StorageOptions.RootOf(storage.Value, environment), organization.Id));
            if (restored is not null)
            {
                await restored.RemoveMarkerAsync(cancellationToken);
            }
        }
        else
        {
            await SettleInterruptedRestoreAsync(organization, held, cancellationToken);
        }

        var ring = keys.RingOf(organization);
        await using var backup = await OpenBackup.OpenAsync(folder, organization.Id, organization.Code, manifest => [.. ring.Keys, .. KeysIn(manifest)], cancellationToken);

        await using (var known = admin.OwnerContext(organization))
        {
            KnownMigrations.EnsureRestorable(backup.Manifest.SchemaVersion, known.Database.GetMigrations(), organization.Code);
        }

        // Said before the long work: without its database the organization has no trail to keep. A server restored from
        // the backups has not even its roles.
        if (gone)
        {
            if (!withoutTrail)
            {
                throw new InvalidOperationException($"The database of {organization.Code} is gone, and with it the audit trail written since the backup: it cannot be kept. Restore with --without-trail to go on without it; both audit trails will say so.");
            }

            await admin.RepairRolesAsync(organization, cancellationToken);
        }

        var files = FilesFolder(organization);
        var staged = files + RestoreSuffix;
        var database = await admin.CreateRestoreDatabaseAsync(organization, cancellationToken);
        RestoreMarker marker;
        RestoreOutcome outcome;
        var count = 0;
        try
        {
            await using (var dump = backup.OpenDump())
            {
                await tools.RestoreAsync(new NpgsqlConnectionStringBuilder(databases.OwnerConnectionStringOf(organization)) { Database = database }.ConnectionString, organization.Code, [], dump, cancellationToken);
            }

            // A backup of an older schema is brought up to date before it is put in place (the registry names the latest).
            await admin.MigrateAsync(organization, database, cancellationToken);
            var erased = await EraseAgainAsync(organization, database, cancellationToken);
            try
            {
                await admin.AnalyzeAsync(organization, database, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The data is whole without the statistics; autovacuum gathers them later.
                LogNotAnalyzed(logger, organization.Code, exception);
            }

            if (Directory.Exists(staged))
            {
                Directory.Delete(staged, recursive: true);
            }

            DurableMoves.CreatePrivateFolder(staged);
            await ZipFile.ExtractToDirectoryAsync(backup.Files, staged, cancellationToken);

            // The registry forgets a key once no file of the organization needs it: the files of an older backup get the
            // current one before they come back.
            var unreadable = await RenewKeysAsync(staged, new FileKeyRing(ring.Current, [.. ring.Keys.Skip(1), .. backup.Keys.Keys]), cancellationToken);

            // The staged files — unpacking flushes none of them — and the entries of their folders are on the disk before
            // the marker, and so before the old files are deleted (review R5-Y07).
            DurableMoves.SyncTree(staged);
            if (restored is not null)
            {
                count = await restored.StageAsync(staged, cancellationToken);
                Directory.Delete(staged, recursive: true);
            }

            // Last, so nothing written to the current trail while the backup was unpacked is missing from its archive.
            var replaced = await KeepTrailAsync(organization, withoutTrail, held, cancellationToken);
            var (restore, details, problems) = await trails.RecordAsync(organization, database, backup.Manifest, replaced, erased, cancellationToken);
            marker = new RestoreMarker(organization.Id, Path.GetFullPath(folder), timeProvider.GetUtcNow(), restore, details);
            outcome = new RestoreOutcome(backup.Manifest, replaced, problems, !CryptographicOperations.FixedTimeEquals(backup.Keys.Current, ring.Current), unreadable, erased);
        }
        catch
        {
            await admin.DropRestoreDatabaseAsync(organization, database, CancellationToken.None);
            if (Directory.Exists(staged))
            {
                Directory.Delete(staged, recursive: true);
            }

            if (restored is not null)
            {
                await restored.UnstageAsync();
            }

            throw;
        }

        // From here on the replacement is finished whatever happens to this process: the marker says so to the next start,
        // restore or resumption (review R5-N08).
        await EnsureHeldAsync(held, cancellationToken);
        if (restored is not null)
        {
            await restored.WriteAsync(new ObjectRestoreMarker(marker, count, InPlace: false), cancellationToken);
        }
        else
        {
            await WriteMarkerAsync(marker, cancellationToken);
        }

        await ReplaceAsync(organization, held, cancellationToken);
        return outcome;
    }

    /// <summary>
    /// Finishes a restore an ended process left between its marker and the end of the replacement (review R5-N08): the
    /// restored database takes the organization's name when it has not yet (<see cref="OrganizationDatabaseAdmin.ReplaceDatabaseAsync"/>
    /// gives an old database left aside its name back first), the restored files take the place of the old ones, the
    /// restore is recorded in the platform's trail (once: the marker carries the entry), and the marker goes.
    /// Both were whole before the marker was written, so the restore the operator asked for is completed, never half kept. When neither the restored database nor the organization's own exists, nothing is guessed: the marker stays
    /// and the organization stays unavailable with the reason (an exception the start logs). The caller holds the
    /// organization's lifecycle lock.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="held">The organization's lifecycle lock (null: a test without one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when an interrupted restore was finished.</returns>
    public async Task<bool> SettleInterruptedRestoreAsync(Organization organization, MasterLock? held, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (ObjectsOf(organization) is { } restored)
        {
            if (await restored.ReadAsync(cancellationToken) is null)
            {
                return false;
            }

            LogFinishingRestore(logger, organization.Code, restored.Address);
            await ReplaceAsync(organization, held, cancellationToken);
            return true;
        }

        var marker = RestoringMarkerOf(StorageOptions.RootOf(storage.Value, environment), organization.Id);
        if (!File.Exists(marker))
        {
            return false;
        }

        LogFinishingRestore(logger, organization.Code, marker);
        await ReplaceAsync(organization, held, cancellationToken);
        return true;
    }

    /// <summary>
    /// Writes the manifest of a backup and its seal, durably.
    /// </summary>
    /// <param name="folder">The backup folder being written.</param>
    /// <param name="manifest">The manifest (its parts describe the files already written).</param>
    /// <param name="key">The key of the backup.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal static async Task WriteManifestAsync(string folder, BackupManifest manifest, byte[] key, CancellationToken cancellationToken)
    {
        var content = JsonSerializer.SerializeToUtf8Bytes(manifest, BackupFolder.Json);
        await BackupFolder.WriteAsync(Path.Combine(folder, ManifestFile), content, cancellationToken);
        await BackupFolder.WriteAsync(Path.Combine(folder, SealFile), BackupFolder.SealOf(key, manifest.BackupId, content), cancellationToken);
    }

    /// <summary>
    /// Gives the unpacked files of a backup the organization's current key where they have another one.
    /// </summary>
    /// <param name="folder">The unpacked files.</param>
    /// <param name="ring">The organization's keys and the backup's.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files none of the keys opens: they stay as the backup had them.</returns>
    private static async Task<List<string>> RenewKeysAsync(string folder, FileKeyRing ring, CancellationToken cancellationToken)
    {
        List<string> unreadable = [];
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToList())
        {
            var stored = Path.GetRelativePath(folder, file).Replace('\\', '/');
            try
            {
                await FileKeyRotation.RewriteAsync(file, stored, ring, verify: false, cancellationToken);
            }
            catch (CryptographicException)
            {
                unreadable.Add(stored);
            }
        }

        return unreadable;
    }

    /// <summary>
    /// Removes a marker, its folder's entry made durable (a crash right after must not bring it back).
    /// </summary>
    /// <param name="marker">The marker.</param>
    private static void RemoveMarker(string marker)
    {
        if (!File.Exists(marker))
        {
            return;
        }

        File.Delete(marker);
        if (Path.GetDirectoryName(marker) is { } parent)
        {
            DurableMoves.Sync(parent);
        }
    }

    /// <summary>
    /// Confirms that the caller still holds its lock before a step that cannot be undone (review R5-W02).
    /// </summary>
    /// <param name="held">The lock, or <see langword="null"/> when the caller holds none (a test).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static Task EnsureHeldAsync(MasterLock? held, CancellationToken cancellationToken)
        => held is null ? Task.CompletedTask : held.EnsureHeldAsync(cancellationToken);

    /// <summary>
    /// Logs that a restore an ended process left is finished (review R5-N08).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="marker">The marker found.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A restore of the organization {Code} was interrupted while its database and files replaced the old ones ({Marker}); the replacement is finished now")]
    private static partial void LogFinishingRestore(ILogger logger, string code, string marker);

    /// <summary>
    /// Logs that the statistics of a restored database were not gathered.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The restored database of the organization {Code} was not analyzed: its queries may be slow until autovacuum gathers the statistics (or run ANALYZE there as its owner)")]
    private static partial void LogNotAnalyzed(ILogger logger, string code, Exception exception);

    /// <summary>
    /// Logs a restore that goes on without the current audit trail, as the operator allowed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">Why it cannot be kept.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "The current audit trail of the organization {Code} cannot be kept; its restore goes on without it, as the operator asked (--without-trail)")]
    private static partial void LogTrailLost(ILogger logger, string code, Exception? exception);

    /// <summary>
    /// The folder of the organization's files.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The folder.</returns>
    private string FilesFolder(Organization organization)
        => StorageOptions.OrganizationFolder(StorageOptions.RootOf(storage.Value, environment), organization.Id);

    /// <summary>
    /// The files of an organization's restore in the object storage.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>What replaces them, or <see langword="null"/> when the files are in the folder.</returns>
    private RestoredObjects? ObjectsOf(Organization organization) => stores?.Objects is { } objects ? new RestoredObjects(objects, organization.Id) : null;

    /// <summary>
    /// The keys a backup carries, as far as this installation decrypts them. The manifest is not authenticated yet: a key
    /// decrypts only when this installation encrypted it for this organization.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <returns>The keys.</returns>
    private IEnumerable<byte[]> KeysIn(BackupManifest manifest)
    {
        foreach (var value in new[] { manifest.FileKey, manifest.PreviousFileKey }.OfType<string>())
        {
            byte[] key;
            try
            {
                key = secrets.UnprotectFileKey(OrganizationSecrets.OwnerOf(manifest.OrganizationId), value);
            }
            catch (Exception exception) when (exception is CryptographicException or FormatException)
            {
                continue;
            }

            yield return key;
        }
    }

    /// <summary>
    /// Erases in the restored database whoever was erased since the backup: the accounts erased in the master and those
    /// only the record outside it names (review R5-D05: a person the master does not hold any more, or holds again).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="database">The restored database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many copies held data.</returns>
    private async Task<int> EraseAgainAsync(Organization organization, string database, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var erased = await ErasedAccounts.ReadAsync(scope.ServiceProvider.GetRequiredService<MasterDbContext>(), scope.ServiceProvider.GetService<ErasureLedger>(), cancellationToken);
        await using var restored = admin.OwnerContext(organization, database);
        return await ErasedAccounts.ApplyAsync(restored, erased, scope.ServiceProvider.GetServices<IMemberTraces>(), cancellationToken);
    }

    /// <summary>
    /// Keeps the audit trail the restore replaces, or — only when the operator allowed it — says why it is lost.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="withoutTrail">Whether the operator allowed to go on without it.</param>
    /// <param name="held">The organization's lifecycle lock (null: a test without one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What became of it.</returns>
    private async Task<ReplacedTrail> KeepTrailAsync(Organization organization, bool withoutTrail, MasterLock? held, CancellationToken cancellationToken)
    {
        if (!await admin.DatabaseExistsAsync(organization, cancellationToken))
        {
            LogTrailLost(logger, organization.Code, null);
            return new ReplacedTrail(null, 0, null, "бази даних організації не було");
        }

        try
        {
            return await trails.KeepAsync(organization, held, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (!withoutTrail)
            {
                throw new InvalidOperationException($"The current audit trail of {organization.Code} cannot be kept, so nothing was replaced: {exception.Message} Repair the cause, or restore with --without-trail to go on without it; both audit trails will say so.", exception);
            }

            LogTrailLost(logger, organization.Code, exception);
            return new ReplacedTrail(null, 0, null, exception.Message);
        }
    }

    /// <summary>
    /// Writes the marker of a replacement under way durably (a temporary file flushed to the disk, then moved into place
    /// with its folder synchronized).
    /// </summary>
    /// <param name="content">The marker.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task WriteMarkerAsync(RestoreMarker content, CancellationToken cancellationToken)
    {
        var marker = RestoringMarkerOf(StorageOptions.RootOf(storage.Value, environment), content.Organization);
        var temporary = marker + TemporarySuffix;
        await using (var written = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
        {
            await JsonSerializer.SerializeAsync(written, content, BackupFolder.Json, cancellationToken);
            await written.FlushAsync(cancellationToken);
            written.Flush(flushToDisk: true);
        }

        DurableMoves.MoveFile(temporary, marker, overwrite: true);
    }

    /// <summary>
    /// Puts the restored database and files in place of the old ones and removes the marker (a restore, or one an ended
    /// process left: every step may run again). The marker goes only when both took their place.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="held">The organization's lifecycle lock (null: a test without one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">When neither the restored database nor the organization's own exists:
    /// the marker stays and the organization unavailable.</exception>
    private async Task ReplaceAsync(Organization organization, MasterLock? held, CancellationToken cancellationToken)
    {
        await EnsureHeldAsync(held, cancellationToken);
        if (await admin.RestoreDatabaseExistsAsync(organization, cancellationToken))
        {
            await admin.ReplaceDatabaseAsync(organization, organization.DatabaseName + OrganizationDatabaseAdmin.RestoreSuffix, cancellationToken);
        }
        else if (await admin.DatabaseExistsAsync(organization, cancellationToken))
        {
            // The restored database took the name before the process ended; the old one may still be aside.
            await admin.DropReplacedDatabaseAsync(organization, cancellationToken);
        }
        else
        {
            throw new InvalidOperationException($"A restore of the organization {organization.Code} was interrupted, and neither its restored database ({organization.DatabaseName}{OrganizationDatabaseAdmin.RestoreSuffix}) nor its own ({organization.DatabaseName}) exists: the organization stays unavailable. Restore it again from a backup (restore {organization.Code} FOLDER) or delete it.");
        }

        if (ObjectsOf(organization) is { } restored)
        {
            await EnsureHeldAsync(held, cancellationToken);
            if (await restored.ReadAsync(cancellationToken) is { } under)
            {
                await restored.PlaceAsync(under, cancellationToken);
                if (under.Restore.Announcement is { } text)
                {
                    await trails.AnnounceAsync(organization, under.Restore.Restore, text, cancellationToken);
                }

                await restored.RemoveMarkerAsync(cancellationToken);
            }

            return;
        }

        var files = FilesFolder(organization);
        var staged = files + RestoreSuffix;
        var previous = files + PreviousSuffix;
        await EnsureHeldAsync(held, cancellationToken);
        if (Directory.Exists(staged))
        {
            if (Directory.Exists(previous) && Directory.Exists(files))
            {
                // Left by a replacement before this one: the current files are the organization's.
                Directory.Delete(previous, recursive: true);
            }

            if (Directory.Exists(files))
            {
                DurableMoves.MoveFolder(files, previous);
            }

            DurableMoves.MoveFolder(staged, files);
        }
        else if (Directory.Exists(previous) && !Directory.Exists(files))
        {
            // Nothing staged (a replacement of an earlier version cut off between its two moves): the old files are the
            // organization's until restored ones take their place.
            DurableMoves.MoveFolder(previous, files);
        }

        if (Directory.Exists(previous))
        {
            Directory.Delete(previous, recursive: true);
        }

        // The platform's trail says it before the marker goes, so a restore cut off here is still recorded.
        var marker = RestoringMarkerOf(StorageOptions.RootOf(storage.Value, environment), organization.Id);
        if (File.Exists(marker)
            && JsonSerializer.Deserialize<RestoreMarker>(await File.ReadAllBytesAsync(marker, cancellationToken), BackupFolder.Json) is { Announcement: { } announcement } content)
        {
            await trails.AnnounceAsync(organization, content.Restore, announcement, cancellationToken);
        }

        RemoveMarker(marker);
    }
}
