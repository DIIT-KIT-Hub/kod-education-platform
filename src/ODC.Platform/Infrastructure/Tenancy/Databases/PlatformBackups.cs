using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Tenancy.Backups;
using ODC.Platform.Infrastructure.Tenancy.Members;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): backs up and restores the platform's folder

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// Backs up the platform — the master database (accounts, the registry with the keys of every organization, the key ring of
/// Data Protection, the news, the requests) and the platform's files — and restores it on a server that lost it (audit
/// finding DB-06). A plain <c>pg_dump</c> of the master would leave taxpayer numbers and personal data readable to whoever
/// finds the file.
/// <para>
/// Which key opens it when the master is gone: not the platform's key, which lives in that master, but the certificate of
/// <c>DataProtection:CertificatePath</c>. Production cannot start without it, it is kept apart from the databases, and
/// without it the restored master would be useless anyway, since the keys in it are encrypted for the same certificate; so
/// a backup asks the operator to keep no second secret. Each backup has a random key of its own, encrypted for the
/// certificate (RSA-OAEP), and the manifest — which lists the files with their sizes and digests — is signed with it
/// (RSA-PSS): a backup somebody else wrote, or one put together from parts of several, is refused. A backup made before the
/// certificate was replaced opens with it among <c>DataProtection:PreviousCertificates</c>.
/// </para>
/// </summary>
/// <param name="master">The master database's accounts.</param>
/// <param name="admin">Creates the master database when it is missing.</param>
/// <param name="tools">Runs <c>pg_dump</c> and <c>pg_restore</c>.</param>
/// <param name="scopes">Creates the scopes of the master database.</param>
/// <param name="completion">Finishes a restore.</param>
/// <param name="keys">The keys of the platform's files.</param>
/// <param name="ledger">The record of the erased accounts.</param>
/// <param name="options">The settings (the backup folder).</param>
/// <param name="storage">The storage settings.</param>
/// <param name="configuration">The configuration (the certificates, the log's table).</param>
/// <param name="environment">The host environment.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="stores">Where the files are (null: the private folder).</param>
public sealed class PlatformBackups(
    MasterDatabase master,
    OrganizationDatabaseAdmin admin,
    PostgresTools tools,
    IServiceScopeFactory scopes,
    PlatformRestoreCompletion completion,
    FileKeys keys,
    ErasureLedger ledger,
    IOptions<OrganizationOptions> options,
    IOptions<StorageOptions> storage,
    IConfiguration configuration,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    BlobStores? stores = null)
{
    /// <summary>
    /// The version of the backup format this version writes and restores.
    /// </summary>
    public const int Format = 1;

    /// <summary>
    /// The signature of the manifest in a backup folder.
    /// </summary>
    public const string SignatureFile = "manifest.sig";

    /// <summary>
    /// What precedes the manifest in the signed bytes, so no other signature of the certificate passes for one of these.
    /// </summary>
    private static readonly byte[] SignatureContext = "ODC platform backup\n"u8.ToArray();

    /// <summary>
    /// Backs up the master database and the platform's files into a new folder
    /// (<c>Organizations:BackupRoot/platform-&lt;moment&gt;</c>), whole under its name or left as <c>….tmp</c>. The log's
    /// table is left out: it is not data of the cabinet; so are the rows of the sign-ins, which a restore ends anyway
    /// (review R5-C06). It holds the lock of the platform's file key all the while (review R5-C04): a change of that key
    /// beginning after the dump would leave files in the backup that no key in the dump opens. That every packed file reads
    /// with one the dump carries is checked at the end; the backup is kept with those that do not, since they may be damaged
    /// for good, and they are named.
    /// </summary>
    /// <param name="scheduled">Whether the schedule makes it: its folder's name says so, and the schedule may delete it later.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The folder of the backup and the files in it that do not read.</returns>
    /// <exception cref="InvalidOperationException">When no certificate is configured, or a tool failed.</exception>
    public async Task<PlatformBackupOutcome> BackupAsync(bool scheduled, CancellationToken cancellationToken)
    {
        var certificate = KeyProtectionCertificates.Load(configuration, environment).Current ?? throw new InvalidOperationException(
            "A backup of the platform is encrypted for the certificate of DataProtection:CertificatePath, and none is configured: the backup could not be opened on another server (docs/DEPLOYMENT.md).");
        await tools.CheckAsync("pg_dump", cancellationToken);

        // Waits for a change of the platform's file key under way, as rotate-file-key platform waits for this backup.
        await using var work = await MasterLocks.TakeAsync(master.OwnerConnectionString, MasterLocks.PlatformFiles, Timeout.InfiniteTimeSpan, cancellationToken);
        keys.ForgetPlatformKeys();
        var ring = await keys.GetPlatformRingAsync(cancellationToken);

        // Whoever was erased up to now is in the record a restore of an older backup reads (review R5-C03).
        await ledger.CompleteAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var folder = Path.Combine(
            Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.Value.BackupRoot)),
            string.Create(CultureInfo.InvariantCulture, $"{AuditArchives.PlatformTrail}-{now:yyyyMMdd-HHmmss}{(scheduled ? BackupSchedule.FolderSuffix : string.Empty)}"));
        if (Directory.Exists(folder))
        {
            throw new InvalidOperationException($"The backup folder {folder} exists already.");
        }

        var temporary = folder + OrganizationBackups.TemporarySuffix;
        if (Directory.Exists(temporary))
        {
            Directory.Delete(temporary, recursive: true);
        }

        DurableMoves.CreatePrivateFolder(temporary);
        var key = RandomNumberGenerator.GetBytes(32);
        try
        {
            var id = Guid.NewGuid();
            string? schema;
            string signIns;
            await using (var owner = master.OwnerContext(TimeSpan.FromSeconds(options.Value.MigrationTimeoutSeconds)))
            {
                schema = (await owner.Database.GetAppliedMigrationsAsync(cancellationToken)).LastOrDefault();
                signIns = owner.Model.FindEntityType(typeof(RefreshTokenFamily))?.GetTableName() ?? throw new InvalidOperationException("The sign-ins have no table.");
            }

            await using (var target = new FileStream(Path.Combine(temporary, OrganizationBackups.DumpFile), FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                await tools.DumpAsync(
                    master.OwnerConnectionString,
                    "the master database",
                    [$"--exclude-table=public.\"{LogTable()}\"", $"--exclude-table-data=public.\"{signIns}\""],
                    dump => EncryptedFile.EncryptAsync(dump, target, key, BackupFolder.DumpBinding(id), cancellationToken),
                    cancellationToken);
                await target.FlushAsync(cancellationToken);
                target.Flush(flushToDisk: true);
            }

            var platform = StorageOptions.PlatformFolder(StorageOptions.RootOf(storage.Value, environment));
            var packed = Path.Combine(temporary, OrganizationBackups.FilesFile);
            List<string> unreadable;
            if (stores?.Objects is { } objects)
            {
                await BackupFolder.PackObjectsAsync(objects, BlobNames.Platform, packed, cancellationToken);
                unreadable = await FileKeyRotation.FindUnreadableObjectsAsync(objects, BlobNames.Platform, ring, cancellationToken);
            }
            else
            {
                await BackupFolder.PackAsync(platform, packed, cancellationToken);
                unreadable = await FileKeyRotation.FindUnreadableAsync(platform, ring, cancellationToken);
            }

            await WriteManifestAsync(
                temporary,
                new PlatformBackupManifest(
                    Format,
                    id,
                    master.DatabaseName,
                    schema,
                    now,
                    WrapKey(certificate, key),
                    FingerprintOf(certificate),
                    [await BackupFolder.DescribeAsync(temporary, OrganizationBackups.DumpFile, cancellationToken), await BackupFolder.DescribeAsync(temporary, OrganizationBackups.FilesFile, cancellationToken)]),
                certificate,
                cancellationToken);
            DurableMoves.Sync(temporary);

            // A lost lock may have let a change of the key in: the dump and the files need not belong together then.
            await work!.EnsureHeldAsync(cancellationToken);
            DurableMoves.MoveFolder(temporary, folder);
            return new PlatformBackupOutcome(folder, unreadable);
        }
        catch
        {
            if (Directory.Exists(temporary))
            {
                Directory.Delete(temporary, recursive: true);
            }

            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Reads a backup of the platform whole, as a restore does before it changes anything.
    /// </summary>
    /// <param name="folder">The backup folder.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">When it is not one whole backup of this installation.</exception>
    public async Task VerifyAsync(string folder, CancellationToken cancellationToken)
    {
        var (_, key, files) = await OpenAsync(folder, KeyProtectionCertificates.Load(configuration, environment), cancellationToken);
        CryptographicOperations.ZeroMemory(key);
        await files.DisposeAsync();
    }

    /// <summary>
    /// Restores a backup of the platform on a server that lost its master: only into a database that does not exist (it is
    /// created) or holds nothing yet but the log, never over a cabinet that has data. The whole backup is read and checked
    /// first. The platform's files take their place before the dump is restored in one transaction, so a failure leaves the
    /// master empty and the command may run again; a folder of files already there is moved aside, not deleted. Then the
    /// master is migrated to this version, its application role prepared, and what the copy must not bring back undone
    /// (<see cref="PlatformRestoreCompletion"/>: sign-ins, erased accounts, decided deletions), which a marker written
    /// before the dump goes in remembers: run again after a cut, the command goes on from there (review R5-C06). A backup
    /// whose schema this version does not know is refused before anything is touched (review R5-B01).
    /// </summary>
    /// <param name="folder">The backup folder.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="InvalidOperationException">When the backup is not one whole backup of this installation, or the
    /// master holds data.</exception>
    public async Task<PlatformRestoreOutcome> RestoreAsync(string folder, CancellationToken cancellationToken)
    {
        var certificates = KeyProtectionCertificates.Load(configuration, environment);
        await tools.CheckAsync("pg_restore", cancellationToken);
        var (manifest, key, files) = await OpenAsync(folder, certificates, cancellationToken);
        await using var packed = files;
        if (manifest.DatabaseName != master.DatabaseName)
        {
            // The organizations' databases and roles are named after the master.
            throw new InvalidOperationException($"The backup is of the master database {manifest.DatabaseName}, and ConnectionStrings:Database names {master.DatabaseName}: restore it under its own name.");
        }

        await using (var known = master.OwnerContext(TimeSpan.FromSeconds(options.Value.MigrationTimeoutSeconds)))
        {
            KnownMigrations.EnsureRestorable(manifest.SchemaVersion, known.Database.GetMigrations(), "the platform");
        }

        await admin.EnsureMasterDatabaseAsync(master, cancellationToken);
        await using var scope = scopes.CreateAsyncScope();
        var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
        await using var start = await initializer.HoldStartLockAsync(cancellationToken);
        var holdsTables = await completion.HoldsTablesAsync(cancellationToken);
        if (holdsTables && await completion.ReadAsync(cancellationToken) is { } unfinished)
        {
            // Cut off after the dump got in: the files took their place before it. The operator who runs the command
            // again with that very backup says that a restore was under way, also when the process ended before it
            // recorded that the dump went in (review R5-D06).
            if (unfinished.BackupId != manifest.BackupId)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"A restore of another backup ({unfinished.BackupId:N} of {unfinished.BackupCreatedAt:u}) is not finished here: run the command with that backup's folder, or start the cabinet, which finishes it."));
            }

            await initializer.PrepareRestoredMasterAsync(start, cancellationToken);
            if (await completion.FinishAsync(unfinished, start, cancellationToken) is { } finished)
            {
                return finished;
            }

            // Tables without an account beside the marker: an earlier version's migrate or start ran on the empty master
            // the dump never got into (review R5-D01). The backup is intact, and nothing of a cabinet is in the tables.
            throw new InvalidOperationException($"The database {master.DatabaseName} holds tables but no account: a migration ran on the empty database before the dump of this restore went in. Nothing of a cabinet is in it; drop it (docs/ORGANIZATION-DATABASES.md) and run the restore again with the same folder.");
        }

        if (holdsTables)
        {
            throw new InvalidOperationException($"The database {master.DatabaseName} holds tables already. A backup of the platform is restored only on a server that lost it: nothing is replaced. If this database is not needed (a new server the cabinet was started on by mistake), drop it first (docs/DEPLOYMENT.md).");
        }

        var target = StorageOptions.PlatformFolder(StorageOptions.RootOf(storage.Value, environment));
        var staged = target + ".restore";
        if (Directory.Exists(staged))
        {
            Directory.Delete(staged, recursive: true);
        }

        DurableMoves.CreatePrivateFolder(staged);
        await ZipFile.ExtractToDirectoryAsync(packed, staged, cancellationToken);
        DurableMoves.SyncTree(staged);
        string? aside = null;
        var moment = timeProvider.GetUtcNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        if (stores?.Objects is { } objects)
        {
            // Cut off anywhere here, the master is still empty: the command run again moves what is there aside and
            // uploads the backup's files whole.
            var replaced = $"platform.replaced-{moment}/";
            if (await objects.HoldsAsync(BlobNames.Platform, cancellationToken))
            {
                await objects.MoveAllAsync(BlobNames.Platform, replaced, cancellationToken);
                aside = objects.AddressOf(replaced);
            }

            await objects.UploadFolderAsync(staged, BlobNames.Platform, cancellationToken);
            Directory.Delete(staged, recursive: true);
        }
        else
        {
            if (Directory.Exists(target))
            {
                aside = $"{target}.replaced-{moment}";
                DurableMoves.MoveFolder(target, aside);
            }

            DurableMoves.MoveFolder(staged, target);
        }

        var marker = new PlatformRestoreMarker(Guid.CreateVersion7(), manifest.BackupId, manifest.CreatedAt, manifest.Parts.Single(static part => part.Name == OrganizationBackups.DumpFile).Sha256, aside);
        await start.EnsureHeldAsync(cancellationToken);
        await completion.WriteAsync(marker, cancellationToken);
        await using (var dump = BackupFolder.OpenDump(folder, key, manifest.BackupId))
        {
            await tools.RestoreAsync(master.OwnerConnectionString, "the master database", ["--single-transaction"], dump, cancellationToken);
        }

        // The dump is in, whole: the marker says so from here on (review R5-D06). A start that finds the marker without
        // this record never takes the master for a restored one; the command run again does, since it names the backup.
        marker = marker with { LoadedAt = timeProvider.GetUtcNow() };
        await completion.WriteAsync(marker, cancellationToken);

        // This process looked into the master while it was empty, and Npgsql remembers the types of a database: the
        // extension types the dump brought (citext) are unknown to it until they are read again, for the owner's
        // connections here and for the application's once its role signs in.
        await ReloadTypesAsync(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Pooling = false }.ConnectionString, cancellationToken);
        await initializer.PrepareRestoredMasterAsync(start, cancellationToken);
        await ReloadTypesAsync(master.ApplicationConnectionString, cancellationToken);

        // From here on the restored key ring is there: nothing in this process asked for a key before.
        return await completion.FinishAsync(marker, start, cancellationToken)
            ?? throw new InvalidOperationException("The restored master database holds no account: the backup is not one of a cabinet that worked.");
    }

    /// <summary>
    /// Encrypts the key of a backup for a certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="key">The key.</param>
    /// <returns>The encrypted key (base64).</returns>
    internal static string WrapKey(X509Certificate2 certificate, byte[] key)
    {
        using var rsa = certificate.GetRSAPublicKey() ?? throw new InvalidOperationException("The certificate of DataProtection:CertificatePath has no RSA key.");
        return Convert.ToBase64String(rsa.Encrypt(key, RSAEncryptionPadding.OaepSHA256));
    }

    /// <summary>
    /// The SHA-256 fingerprint of a certificate.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The fingerprint (hexadecimal).</returns>
    internal static string FingerprintOf(X509Certificate2 certificate) => certificate.GetCertHashString(HashAlgorithmName.SHA256);

    /// <summary>
    /// Writes the manifest of a backup and its signature, durably.
    /// </summary>
    /// <param name="folder">The backup folder being written.</param>
    /// <param name="manifest">The manifest (its parts describe the files already written).</param>
    /// <param name="certificate">The certificate that signs it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    internal static async Task WriteManifestAsync(string folder, PlatformBackupManifest manifest, X509Certificate2 certificate, CancellationToken cancellationToken)
    {
        using var rsa = certificate.GetRSAPrivateKey() ?? throw new InvalidOperationException("The certificate of DataProtection:CertificatePath has no RSA private key.");
        var content = JsonSerializer.SerializeToUtf8Bytes(manifest, BackupFolder.Json);
        await BackupFolder.WriteAsync(Path.Combine(folder, OrganizationBackups.ManifestFile), content, cancellationToken);
        await BackupFolder.WriteAsync(Path.Combine(folder, SignatureFile), rsa.SignData([.. SignatureContext, .. content], HashAlgorithmName.SHA256, RSASignaturePadding.Pss), cancellationToken);
    }

    /// <summary>
    /// Reads and checks a backup of the platform whole: the signature of its manifest, its files as the manifest lists them,
    /// every chunk of the dump and every packed file.
    /// </summary>
    /// <param name="folder">The backup folder.</param>
    /// <param name="certificates">The certificates of the installation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The manifest, the key of the dump and the packed files, open since they were checked.</returns>
    /// <exception cref="InvalidOperationException">When it is not one whole backup signed with one of the certificates.</exception>
    internal static async Task<(PlatformBackupManifest Manifest, byte[] Key, FileStream Files)> OpenAsync(string folder, KeyProtectionCertificates certificates, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(certificates);
        if (certificates.Current is null)
        {
            throw new InvalidOperationException("A backup of the platform opens with the certificate it was made with: set DataProtection:CertificatePath and DataProtection:CertificatePassword.");
        }

        var (content, format) = await BackupFolder.ReadManifestAsync(folder, cancellationToken);
        var signature = new FileInfo(Path.Combine(folder, SignatureFile)) is { Exists: true, Length: <= 4096 } file ? await File.ReadAllBytesAsync(file.FullName, cancellationToken) : [];
        byte[] signed = [.. SignatureContext, .. content];
        var certificate = certificates.List().FirstOrDefault(candidate => IsSignedBy(candidate, signed, signature)) ?? throw new InvalidOperationException(
            $"The manifest carries no signature of this installation's certificate: it is not a backup of the platform, it was changed, its {SignatureFile} is missing or of another backup, or it was made with a certificate that is not among DataProtection:PreviousCertificates.");
        if (format != Format)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The backup is of the format {format}; this version restores the format {Format}."));
        }

        var manifest = JsonSerializer.Deserialize<PlatformBackupManifest>(content, BackupFolder.Json) ?? throw new InvalidOperationException("The manifest of the backup does not read.");
        using var rsa = certificate.GetRSAPrivateKey() ?? throw new InvalidOperationException("The certificate of the backup has no RSA private key here.");
        var key = rsa.Decrypt(Convert.FromBase64String(manifest.Key), RSAEncryptionPadding.OaepSHA256);
        await (await BackupFolder.OpenPartAsync(folder, manifest.Parts, OrganizationBackups.DumpFile, cancellationToken)).DisposeAsync();
        await BackupFolder.CheckDumpAsync(folder, key, manifest.BackupId, cancellationToken);
        var files = await BackupFolder.OpenPartAsync(folder, manifest.Parts, OrganizationBackups.FilesFile, cancellationToken);
        try
        {
            await BackupFolder.CheckFilesAsync(files, cancellationToken);
            return (manifest, key, files);
        }
        catch
        {
            await files.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Whether a certificate's key signed some bytes.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="signed">The bytes.</param>
    /// <param name="signature">The signature.</param>
    /// <returns>The result.</returns>
    private static bool IsSignedBy(X509Certificate2 certificate, byte[] signed, byte[] signature)
    {
        using var rsa = certificate.GetRSAPublicKey();
        return rsa?.VerifyData(signed, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss) == true;
    }

    /// <summary>
    /// Reads the types of the master again for every connection of a connection string: what this process read of them
    /// before the dump got in knows no type the dump created.
    /// </summary>
    /// <param name="connectionString">The connection string, exactly as the connections that follow use it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private static async Task ReloadTypesAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await connection.ReloadTypesAsync(cancellationToken);
    }

    /// <summary>
    /// The log's table, which may be in the master.
    /// </summary>
    /// <returns>Its name.</returns>
    private string LogTable() => configuration["Logs:DatabaseTable"] is { Length: > 0 } table ? table : "logs";
}
