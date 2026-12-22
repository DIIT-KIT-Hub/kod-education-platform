using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Shared.Domain.Tenancy;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): backs up and restores whole organization folders

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// Backs up and restores one organization: its database (<c>pg_dump</c> in the custom format, encrypted with the
/// organization's key: <c>database.dump.odc</c>) and its files (already encrypted: <c>files.zip</c>), with a manifest, in
/// a folder of its own. Restoring one organization touches no other. The key stays in the registry of the master
/// database and goes into the manifest as the registry keeps it (encrypted with Data Protection), so a backup opens only
/// with this installation's Data Protection keys (backed up with the master database) — also after the organization was
/// deleted. A restore writes a durable marker (<see cref="RestoringSuffix"/>, beside the organization's files folder)
/// before the restored database and files take the place of the old ones and removes it once both did (review
/// R5-N08): a process ended in between (a signal, a crash) leaves the marker, and the start, the next backup (review
/// R5-Z01), the next restore and the resumption finish the replacement first
/// (<see cref="SettleInterruptedRestoreAsync"/>), so the organization never serves — and no backup ever holds — a
/// database of one moment with the files of another.
/// </summary>
/// <param name="databases">Where the databases are.</param>
/// <param name="admin">Creates and drops databases.</param>
/// <param name="keys">The keys of the files.</param>
/// <param name="options">The settings (tools and the backup folder).</param>
/// <param name="databaseOptions">The settings of the server (the oldest release the operator trusts).</param>
/// <param name="storage">The storage settings.</param>
/// <param name="environment">The host environment.</param>
/// <param name="logger">The logger.</param>
/// <param name="timeProvider">The clock.</param>
public sealed partial class OrganizationBackups(
    OrganizationDatabases databases,
    OrganizationDatabaseAdmin admin,
    FileKeys keys,
    IOptions<OrganizationOptions> options,
    IOptions<DatabaseOptions> databaseOptions,
    IOptions<StorageOptions> storage,
    IHostEnvironment environment,
    ILogger<OrganizationBackups> logger,
    TimeProvider timeProvider)
{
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
    /// The suffix of the replaced files folder while the restored one takes its place.
    /// </summary>
    private const string PreviousSuffix = ".previous";

    /// <summary>
    /// The JSON settings of the manifest.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// The variables of the server's environment a PostgreSQL tool inherits; everything else (the server's own secrets,
    /// a <c>PGPASSFILE</c> or <c>PGSERVICE</c> pointing elsewhere) stays out of the child process.
    /// </summary>
    private static readonly string[] InheritedVariables = ["PATH", "SystemRoot", "TEMP", "TMP", "LANG", "LD_LIBRARY_PATH"];

    /// <summary>
    /// Reads the whole backup before anything is changed: every chunk of the dump is decrypted and authenticated (a wrong
    /// key, a damaged or cut file stops here) and every entry of the files is read through (its checksum) with a safe
    /// name.
    /// </summary>
    /// <param name="folder">The backup folder.</param>
    /// <param name="key">The organization's key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task VerifyAsync(string folder, byte[] key, CancellationToken cancellationToken)
    {
        await using (var encrypted = File.OpenRead(Path.Combine(folder, DumpFile)))
        await using (var dump = EncryptedFile.Read(encrypted, key, DumpFile))
        {
            await dump.CopyToAsync(Stream.Null, cancellationToken);
        }

        await using var zip = File.OpenRead(Path.Combine(folder, FilesFile));
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name.Length == 0 || name.StartsWith('/') || Path.IsPathRooted(name) || name.Split('/').Any(static part => part is ".." or "."))
            {
                throw new InvalidOperationException($"The backup holds a file with an unsafe name: {entry.FullName}.");
            }

            await using var content = await entry.OpenAsync(cancellationToken);
            await content.CopyToAsync(Stream.Null, cancellationToken);
        }
    }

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
    /// <param name="held">The organization's lifecycle lock (null: a test without one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The folder of the backup.</returns>
    public async Task<string> BackupAsync(Organization organization, MasterLock? held, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        await CheckToolAsync("pg_dump", cancellationToken);
        await SettleInterruptedRestoreAsync(organization, held, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var folder = Path.Combine(
            Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.Value.BackupRoot)),
            string.Create(CultureInfo.InvariantCulture, $"{organization.Code.ToLowerInvariant()}-{now:yyyyMMdd-HHmmss}"));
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
            var key = keys.Of(organization);
            await using (var target = new FileStream(Path.Combine(temporary, DumpFile), FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                using var dump = Start("pg_dump", organization, ["--format=custom", "--no-owner", "--no-privileges"], redirectInput: false);
                var errors = dump.StandardError.ReadToEndAsync(cancellationToken);
                await StopOnFailureAsync(dump, async () =>
                {
                    await EncryptedFile.EncryptAsync(dump.StandardOutput.BaseStream, target, key, DumpFile, cancellationToken);
                    await dump.WaitForExitAsync(cancellationToken);
                });
                if (dump.ExitCode != 0)
                {
                    throw new InvalidOperationException($"pg_dump of {organization.Code} failed: {(await errors).Trim()}");
                }

                await target.FlushAsync(cancellationToken);
                target.Flush(flushToDisk: true);
            }

            var files = FilesFolder(organization);
            await using (var zip = new FileStream(Path.Combine(temporary, FilesFile), FileMode.CreateNew))
            {
                using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
                {
                    if (Directory.Exists(files))
                    {
                        foreach (var file in Directory.EnumerateFiles(files, "*", SearchOption.AllDirectories))
                        {
                            // The files are encrypted already: stored, not compressed. A file written meanwhile under a
                            // temporary name is not part of the organization yet.
                            if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            // The organization keeps working during a backup, so the files are taken after the dump: a
                            // row of the dump finds its file unless the file was deleted in between (its row went with
                            // it then, or the file was no longer used), and such a file is simply left out instead of
                            // failing the whole backup (review M14). A file written after the dump is kept as an extra.
                            try
                            {
                                await archive.CreateEntryFromFileAsync(file, Path.GetRelativePath(files, file).Replace('\\', '/'), CompressionLevel.NoCompression, cancellationToken);
                            }
                            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
                            {
                                // Deleted after it was listed: not part of the organization any more.
                                continue;
                            }
                        }
                    }
                }

                zip.Flush(flushToDisk: true);
            }

            var manifest = new BackupManifest(2, organization.Id, organization.Code, organization.Name, organization.DatabaseName, organization.SchemaVersion, now, organization.FileKey);
            await using (var written = new FileStream(Path.Combine(temporary, ManifestFile), FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(written, manifest, JsonOptions, cancellationToken);
                written.Flush(flushToDisk: true);
            }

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
    /// Replaces a suspended organization's database and files with a backup of the same organization. Nothing of the
    /// organization changes until the whole backup was read and checked (every encrypted chunk of the dump, every entry of
    /// the files) and restored beside it: the dump goes into a database of its own (<c>&lt;database&gt;_rst</c>) that is
    /// migrated to the current schema, the files into a folder of their own; only then do both take the place of the old
    /// ones. A failure before that leaves the organization as it was. The replacement is marked on the disk first and the
    /// mark removed after it (review R5-N08): a replacement the process did not finish is finished by the next start,
    /// restore or resumption (<see cref="SettleInterruptedRestoreAsync"/>). The organization's lifecycle lock is confirmed
    /// before each step that cannot be undone (review R5-W02).
    /// </summary>
    /// <param name="organization">The organization (suspended; its key must be the one the backup was made with).</param>
    /// <param name="folder">The backup folder.</param>
    /// <param name="held">The organization's lifecycle lock (null: a test without one).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The backup's manifest.</returns>
    public async Task<BackupManifest> RestoreAsync(Organization organization, string folder, MasterLock? held, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        organization.EnsureRestorable();
        await CheckToolAsync("pg_restore", cancellationToken);

        // An earlier restore the process did not finish is finished first: its staged database and files would be
        // replaced below, and its old data must not be dropped as if it were a leftover. One that left no database at all
        // cannot be finished: this restore puts both in place, so its marker only goes.
        if (await admin.DatabaseExistsAsync(organization, cancellationToken) || await admin.RestoreDatabaseExistsAsync(organization, cancellationToken))
        {
            await SettleInterruptedRestoreAsync(organization, held, cancellationToken);
        }
        else
        {
            RemoveMarker(RestoringMarkerOf(StorageOptions.RootOf(storage.Value, environment), organization.Id));
        }

        var manifest = JsonSerializer.Deserialize<BackupManifest>(await File.ReadAllTextAsync(Path.Combine(folder, ManifestFile), cancellationToken), JsonOptions)
            ?? throw new InvalidOperationException("The backup has no manifest.");
        if (manifest.OrganizationId != organization.Id)
        {
            throw new InvalidOperationException($"The backup is of the organization {manifest.Code}, not of {organization.Code}.");
        }

        var key = keys.Of(organization);
        await VerifyAsync(folder, key, cancellationToken);

        var files = FilesFolder(organization);
        var staged = files + RestoreSuffix;
        var database = await admin.CreateRestoreDatabaseAsync(organization, cancellationToken);
        try
        {
            await using (var encrypted = File.OpenRead(Path.Combine(folder, DumpFile)))
            await using (var source = EncryptedFile.Read(encrypted, key, DumpFile))
            {
                using var restore = Start("pg_restore", organization, ["--no-owner", "--no-privileges", "--exit-on-error", "--dbname=" + database], redirectInput: true);
                var errors = restore.StandardError.ReadToEndAsync(cancellationToken);
                await StopOnFailureAsync(restore, async () =>
                {
                    await source.CopyToAsync(restore.StandardInput.BaseStream, cancellationToken);
                    restore.StandardInput.Close();
                    await restore.WaitForExitAsync(cancellationToken);
                });
                if (restore.ExitCode != 0)
                {
                    throw new InvalidOperationException($"pg_restore of {organization.Code} failed: {(await errors).Trim()}");
                }
            }

            // A backup of an older schema is brought up to date before it is put in place (the registry names the latest).
            await admin.MigrateAsync(organization, database, cancellationToken);

            if (Directory.Exists(staged))
            {
                Directory.Delete(staged, recursive: true);
            }

            DurableMoves.CreatePrivateFolder(staged);
            await ZipFile.ExtractToDirectoryAsync(Path.Combine(folder, FilesFile), staged, cancellationToken);
        }
        catch
        {
            await admin.DropRestoreDatabaseAsync(organization, database, CancellationToken.None);
            if (Directory.Exists(staged))
            {
                Directory.Delete(staged, recursive: true);
            }

            throw;
        }

        // From here on the replacement is finished whatever happens to this process: the marker says so to the next start,
        // restore or resumption (review R5-N08). The staged files — unpacking flushes none of them — and the entries of
        // their folders are on the disk before it, and so before the old files are deleted (review R5-Y07).
        DurableMoves.SyncTree(staged);
        await EnsureHeldAsync(held, cancellationToken);
        await WriteMarkerAsync(organization, folder, cancellationToken);
        await ReplaceAsync(organization, held, cancellationToken);
        return manifest;
    }

    /// <summary>
    /// Finishes a restore an ended process left between its marker and the end of the replacement (review R5-N08): the
    /// restored database takes the organization's name when it has not yet (<see cref="OrganizationDatabaseAdmin.ReplaceDatabaseAsync"/>
    /// gives an old database left aside its name back first), the restored files take the place of the old ones, and the
    /// marker goes. Both were whole before the marker was written, so the restore the operator asked for is completed, never
    /// half kept. When neither the restored database nor the organization's own exists, nothing is guessed: the marker stays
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
    /// Logs a PostgreSQL tool without the known security fixes (audit finding DB-03).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="problem">What is wrong.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Problem}")]
    private static partial void LogOutdatedTool(ILogger logger, string problem);

    /// <summary>
    /// Leaves a tool only the variables it may inherit (<see cref="InheritedVariables"/>).
    /// </summary>
    /// <param name="start">How the tool is started.</param>
    private static void Inherit(ProcessStartInfo start)
    {
        start.Environment.Clear();
        foreach (var name in InheritedVariables)
        {
            if (Environment.GetEnvironmentVariable(name) is { } value)
            {
                start.Environment[name] = value;
            }
        }
    }

    /// <summary>
    /// Runs the work of a tool's process and kills the process with its children when the work fails or is cancelled,
    /// so a cancelled backup leaves no <c>pg_dump</c> behind holding a connection.
    /// </summary>
    /// <param name="process">The process.</param>
    /// <param name="work">The work.</param>
    /// <returns>A task.</returns>
    private static async Task StopOnFailureAsync(Process process, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // It has exited already.
            }

            throw;
        }
    }

    /// <summary>
    /// The file of a PostgreSQL tool.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <returns>Its path (<see cref="OrganizationOptions.PostgresTools"/>), or its name when the system's path finds it.</returns>
    private string ExecutableOf(string tool)
        => string.IsNullOrWhiteSpace(options.Value.PostgresTools) ? tool : Path.Combine(options.Value.PostgresTools, OperatingSystem.IsWindows() ? tool + ".exe" : tool);

    /// <summary>
    /// Checks a PostgreSQL tool before anything is changed (audit finding DB-03): one of an older major release than the
    /// server's is refused here, with what to install, and one without the known security fixes is a warning.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The tool cannot work with the server.</exception>
    private async Task CheckToolAsync(string tool, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(ExecutableOf(tool)) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add("--version");
        Inherit(start);
        string output;
        using (var process = Process.Start(start) ?? throw new InvalidOperationException($"{tool} did not start."))
        {
            var errors = process.StandardError.ReadToEndAsync(cancellationToken);
            output = string.Empty;
            await StopOnFailureAsync(process, async () =>
            {
                output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
                await errors;
                await process.WaitForExitAsync(cancellationToken);
            });
        }

        var version = PostgresReleases.OfTool(output) ?? throw new InvalidOperationException($"{tool} --version told no version of PostgreSQL: {output.Trim()}");
        if (PostgresReleases.ToolRefusalOf(tool, version, await admin.ReadServerVersionAsync(cancellationToken)) is { } refusal)
        {
            throw new InvalidOperationException(refusal);
        }

        if (PostgresReleases.WarningOf(tool, version, databaseOptions.Value.MinimumServerVersion) is { } warning)
        {
            LogOutdatedTool(logger, warning);
        }
    }

    /// <summary>
    /// Starts a PostgreSQL tool connected to the organization's database as its owner (the password goes through the
    /// environment, never the command line) with a clean environment.
    /// </summary>
    /// <param name="tool">The tool.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="redirectInput">Whether the tool reads the standard input.</param>
    /// <returns>The process.</returns>
    private Process Start(string tool, Organization organization, IEnumerable<string> arguments, bool redirectInput)
    {
        var connection = new NpgsqlConnectionStringBuilder(databases.OwnerConnectionStringOf(organization));
        var start = new ProcessStartInfo(ExecutableOf(tool))
        {
            RedirectStandardOutput = !redirectInput,
            RedirectStandardError = true,
            RedirectStandardInput = redirectInput,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Inherit(start);
        start.Environment["PGHOST"] = connection.Host;
        start.Environment["PGPORT"] = connection.Port.ToString(CultureInfo.InvariantCulture);
        start.Environment["PGUSER"] = connection.Username;
        start.Environment["PGPASSWORD"] = connection.Password;
        start.Environment["PGDATABASE"] = connection.Database;
        foreach (var (name, value) in DatabaseTransport.ToolEnvironment(connection, Environment.GetEnvironmentVariable))
        {
            start.Environment[name] = value;
        }

        return Process.Start(start) ?? throw new InvalidOperationException($"{tool} did not start.");
    }

    /// <summary>
    /// The folder of the organization's files.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The folder.</returns>
    private string FilesFolder(Organization organization)
        => StorageOptions.OrganizationFolder(StorageOptions.RootOf(storage.Value, environment), organization.Id);

    /// <summary>
    /// Writes the marker of a replacement under way durably (a temporary file flushed to the disk, then moved into place
    /// with its folder synchronized): it names the backup, for the log of the start that finds it.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="backup">The backup folder being restored.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task WriteMarkerAsync(Organization organization, string backup, CancellationToken cancellationToken)
    {
        var marker = RestoringMarkerOf(StorageOptions.RootOf(storage.Value, environment), organization.Id);
        var temporary = marker + TemporarySuffix;
        await using (var written = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
        {
            await JsonSerializer.SerializeAsync(written, new { Organization = organization.Id, Backup = Path.GetFullPath(backup), Started = timeProvider.GetUtcNow() }, JsonOptions, cancellationToken);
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

        RemoveMarker(RestoringMarkerOf(StorageOptions.RootOf(storage.Value, environment), organization.Id));
    }
}
