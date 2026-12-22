using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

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
/// <param name="scopes">Creates the scopes of the restored platform.</param>
/// <param name="options">The settings (the backup folder).</param>
/// <param name="storage">The storage settings.</param>
/// <param name="configuration">The configuration (the certificates, the log's table).</param>
/// <param name="environment">The host environment.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class PlatformBackups(
    MasterDatabase master,
    OrganizationDatabaseAdmin admin,
    PostgresTools tools,
    IServiceScopeFactory scopes,
    IOptions<OrganizationOptions> options,
    IOptions<StorageOptions> storage,
    IConfiguration configuration,
    IHostEnvironment environment,
    TimeProvider timeProvider)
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
    /// table is left out: it is not data of the cabinet.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The folder of the backup.</returns>
    /// <exception cref="InvalidOperationException">When no certificate is configured, or a tool failed.</exception>
    public async Task<string> BackupAsync(CancellationToken cancellationToken)
    {
        var certificate = KeyProtectionCertificates.Load(configuration, environment).Current ?? throw new InvalidOperationException(
            "A backup of the platform is encrypted for the certificate of DataProtection:CertificatePath, and none is configured: the backup could not be opened on another server (docs/DEPLOYMENT.md).");
        await tools.CheckAsync("pg_dump", cancellationToken);
        var now = timeProvider.GetUtcNow();
        var folder = Path.Combine(
            Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.Value.BackupRoot)),
            string.Create(CultureInfo.InvariantCulture, $"{AuditArchives.PlatformTrail}-{now:yyyyMMdd-HHmmss}"));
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
            await using (var owner = master.OwnerContext(TimeSpan.FromSeconds(options.Value.MigrationTimeoutSeconds)))
            {
                schema = (await owner.Database.GetAppliedMigrationsAsync(cancellationToken)).LastOrDefault();
            }

            await using (var target = new FileStream(Path.Combine(temporary, OrganizationBackups.DumpFile), FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                await tools.DumpAsync(
                    master.OwnerConnectionString,
                    "the master database",
                    [$"--exclude-table=public.\"{LogTable()}\""],
                    dump => EncryptedFile.EncryptAsync(dump, target, key, BackupFolder.DumpBinding(id), cancellationToken),
                    cancellationToken);
                await target.FlushAsync(cancellationToken);
                target.Flush(flushToDisk: true);
            }

            await BackupFolder.PackAsync(StorageOptions.PlatformFolder(StorageOptions.RootOf(storage.Value, environment)), Path.Combine(temporary, OrganizationBackups.FilesFile), cancellationToken);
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
            DurableMoves.MoveFolder(temporary, folder);
            return folder;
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
    /// Restores a backup of the platform on a server that lost its master: only into a database that does not exist (it is
    /// created) or holds nothing yet but the log, never over a cabinet that has data. The whole backup is read and checked
    /// first. The platform's files take their place before the dump is restored in one transaction, so a failure leaves the
    /// master empty and the command may run again; a folder of files already there is moved aside, not deleted. Then the
    /// master is migrated to this version, its application role prepared, every sign-in of the backup ended (one revoked
    /// since would work again), and the restore recorded in the platform's trail.
    /// </summary>
    /// <param name="folder">The backup folder.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The backup's manifest, and where an existing folder of platform files was moved (none: there was none).</returns>
    /// <exception cref="InvalidOperationException">When the backup is not one whole backup of this installation, or the
    /// master holds data.</exception>
    public async Task<(PlatformBackupManifest Backup, string? Aside)> RestoreAsync(string folder, CancellationToken cancellationToken)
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

        await admin.EnsureMasterDatabaseAsync(master, cancellationToken);
        await using var scope = scopes.CreateAsyncScope();
        var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
        await using var start = await initializer.HoldStartLockAsync(cancellationToken);
        await EnsureEmptyAsync(cancellationToken);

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
        if (Directory.Exists(target))
        {
            aside = string.Create(CultureInfo.InvariantCulture, $"{target}.replaced-{timeProvider.GetUtcNow():yyyyMMdd-HHmmss}");
            DurableMoves.MoveFolder(target, aside);
        }

        DurableMoves.MoveFolder(staged, target);
        await start.EnsureHeldAsync(cancellationToken);
        await using (var dump = BackupFolder.OpenDump(folder, key, manifest.BackupId))
        {
            await tools.RestoreAsync(master.OwnerConnectionString, "the master database", ["--single-transaction"], dump, cancellationToken);
        }

        await initializer.PrepareRestoredMasterAsync(start, cancellationToken);

        // From here on the restored key ring is there: nothing in this process asked for a key before.
        await using var restored = scopes.CreateAsyncScope();
        var context = restored.ServiceProvider.GetRequiredService<MasterDbContext>();
        await context.RefreshTokenFamilies.ExecuteDeleteAsync(cancellationToken);
        restored.ServiceProvider.GetRequiredService<IAuditLogger>().Add(
            AuditActions.PlatformRestored,
            null,
            null,
            string.Create(CultureInfo.InvariantCulture, $"Головну базу і файли платформи відновлено з резервної копії {manifest.BackupId:N} від {manifest.CreatedAt.ToUniversalTime():O} (SHA-256 дампа {manifest.Parts.Single(static part => part.Name == OrganizationBackups.DumpFile).Sha256}); усі сеанси завершено"),
            AuditTrail.Platform);
        await context.SaveChangesAsync(cancellationToken);
        return (manifest, aside);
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
        var certificate = certificates.All.FirstOrDefault(candidate => IsSignedBy(candidate, signed, signature)) ?? throw new InvalidOperationException(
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
    /// The log's table, which may be in the master.
    /// </summary>
    /// <returns>Its name.</returns>
    private string LogTable() => configuration["Logs:DatabaseTable"] is { Length: > 0 } table ? table : "logs";

    /// <summary>
    /// Refuses a master that holds anything but the log's table.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">When it holds a table.</exception>
    private async Task EnsureEmptyAsync(CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(master.OwnerConnectionString) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p') AND c.relname <> @log", connection);
        command.Parameters.AddWithValue("log", LogTable());
        if (await command.ExecuteScalarAsync(cancellationToken) is not 0L)
        {
            throw new InvalidOperationException($"The database {master.DatabaseName} holds tables already. A backup of the platform is restored only on a server that lost it: nothing is replaced. If this database is not needed (a new server the cabinet was started on by mistake), drop it first (docs/DEPLOYMENT.md).");
        }
    }
}
