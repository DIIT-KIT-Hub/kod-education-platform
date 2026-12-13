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
/// deleted.
/// </summary>
/// <param name="databases">Where the databases are.</param>
/// <param name="admin">Creates and drops databases.</param>
/// <param name="keys">The keys of the files.</param>
/// <param name="options">The settings (tools and the backup folder).</param>
/// <param name="storage">The storage settings.</param>
/// <param name="environment">The host environment.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class OrganizationBackups(
    OrganizationDatabases databases,
    OrganizationDatabaseAdmin admin,
    FileKeys keys,
    IOptions<OrganizationOptions> options,
    IOptions<StorageOptions> storage,
    IHostEnvironment environment,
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
    /// Backs up an organization into a new folder. Everything is written into <c>&lt;folder&gt;.tmp</c> first and the
    /// folder gets its name only when the backup is complete, so a folder without the suffix is always a whole backup
    /// (a <c>.tmp</c> one is an interrupted backup and may be deleted).
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The folder of the backup.</returns>
    public async Task<string> BackupAsync(Organization organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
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

        CreatePrivateFolder(temporary);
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
            DurableMoves.MoveFolder(temporary, folder);
            return folder;
        }
        catch
        {
            Directory.Delete(temporary, recursive: true);
            throw;
        }
    }

    /// <summary>
    /// Replaces a suspended organization's database and files with a backup of the same organization. Nothing of the
    /// organization changes until the whole backup was read and checked (every encrypted chunk of the dump, every entry of
    /// the files) and restored beside it: the dump goes into a database of its own (<c>&lt;database&gt;_rst</c>) that is
    /// migrated to the current schema, the files into a folder of their own; only then do both take the place of the old
    /// ones. A failure before that leaves the organization as it was.
    /// </summary>
    /// <param name="organization">The organization (suspended; its key must be the one the backup was made with).</param>
    /// <param name="folder">The backup folder.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The backup's manifest.</returns>
    public async Task<BackupManifest> RestoreAsync(Organization organization, string folder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        organization.EnsureRestorable();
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

            CreatePrivateFolder(staged);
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

        await admin.ReplaceDatabaseAsync(organization, database, cancellationToken);
        var previous = files + PreviousSuffix;
        if (Directory.Exists(previous) && !Directory.Exists(files))
        {
            // A restore cut off between the two moves left the old files aside: they are the organization's until the
            // restored ones take their place.
            DurableMoves.MoveFolder(previous, files);
        }
        else if (Directory.Exists(previous))
        {
            Directory.Delete(previous, recursive: true);
        }

        if (Directory.Exists(files))
        {
            DurableMoves.MoveFolder(files, previous);
        }

        DurableMoves.MoveFolder(staged, files);
        if (Directory.Exists(previous))
        {
            Directory.Delete(previous, recursive: true);
        }

        return manifest;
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
        var executable = string.IsNullOrWhiteSpace(options.Value.PostgresTools) ? tool : Path.Combine(options.Value.PostgresTools, OperatingSystem.IsWindows() ? tool + ".exe" : tool);
        var start = new ProcessStartInfo(executable)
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

        start.Environment.Clear();
        foreach (var name in InheritedVariables)
        {
            if (Environment.GetEnvironmentVariable(name) is { } value)
            {
                start.Environment[name] = value;
            }
        }

        start.Environment["PGHOST"] = connection.Host;
        start.Environment["PGPORT"] = connection.Port.ToString(CultureInfo.InvariantCulture);
        start.Environment["PGUSER"] = connection.Username;
        start.Environment["PGPASSWORD"] = connection.Password;
        start.Environment["PGDATABASE"] = connection.Database;
        start.Environment["PGSSLMODE"] = connection.SslMode switch
        {
            SslMode.Disable => "disable",
            SslMode.Allow => "allow",
            SslMode.Require => "require",
            SslMode.VerifyCA => "verify-ca",
            SslMode.VerifyFull => "verify-full",
            _ => "prefer",
        };
        return Process.Start(start) ?? throw new InvalidOperationException($"{tool} did not start.");
    }

    /// <summary>
    /// The folder of the organization's files.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The folder.</returns>
    private string FilesFolder(Organization organization)
        => StorageOptions.OrganizationFolder(StorageOptions.RootOf(storage.Value, environment), organization.Id);
}
