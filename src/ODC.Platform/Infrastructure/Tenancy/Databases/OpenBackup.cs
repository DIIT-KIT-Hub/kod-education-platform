using System.Security.Cryptography;
using System.Text.Json;
using ODC.Platform.Infrastructure.Files;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// A backup of an organization that was read whole and found to be one backup (audit finding DB-10): its manifest carries
/// the seal of a key of that organization, and its files are the ones the manifest lists.
/// </summary>
/// <param name="Manifest">The manifest.</param>
/// <param name="Folder">The backup folder.</param>
/// <param name="Keys">The keys of the backup: the first one encrypted it, the others may open files in it.</param>
/// <param name="Files">The packed files, open since they were checked.</param>
internal sealed record OpenBackup(BackupManifest Manifest, string Folder, FileKeyRing Keys, FileStream Files) : IAsyncDisposable
{
    /// <summary>
    /// Reads and checks a backup before anything is changed.
    /// </summary>
    /// <param name="folder">The backup folder.</param>
    /// <param name="organization">The organization it must be of.</param>
    /// <param name="code">The organization's code, for the refusal.</param>
    /// <param name="keysOf">The keys the backup may be sealed with: the organization's, and those the (not yet
    /// authenticated) manifest carries encrypted for this installation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The backup.</returns>
    /// <exception cref="InvalidOperationException">When it is of an earlier format or another organization, or not one whole
    /// backup sealed with a key of this organization.</exception>
    public static async Task<OpenBackup> OpenAsync(string folder, Guid organization, string code, Func<BackupManifest, IEnumerable<byte[]>> keysOf, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keysOf);
        var (content, format) = await BackupFolder.ReadManifestAsync(folder, cancellationToken);
        if (format != OrganizationBackups.Format)
        {
            throw new InvalidOperationException(format < OrganizationBackups.Format
                ? $"The backup is of the format {format}, whose parts nothing holds together: this version does not restore it. Make a new backup (backup {code})."
                : $"The backup is of the format {format}, written by a newer version of the cabinet.");
        }

        BackupManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<BackupManifest>(content, BackupFolder.Json) is { Parts: not null } read ? read : throw new JsonException("It lists no files.");
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("The manifest of the backup does not read.", exception);
        }

        if (manifest.OrganizationId != organization)
        {
            throw new InvalidOperationException($"The backup is of the organization {manifest.Code}, not of {code}.");
        }

        var seal = new FileInfo(Path.Combine(folder, OrganizationBackups.SealFile)) is { Exists: true, Length: 32 } file ? await File.ReadAllBytesAsync(file.FullName, cancellationToken) : [];
        List<byte[]> keys = [.. keysOf(manifest)];
        var own = keys.FindIndex(key => CryptographicOperations.FixedTimeEquals(BackupFolder.SealOf(key, manifest.BackupId, content), seal));
        if (own < 0)
        {
            throw new InvalidOperationException($"The manifest of the backup does not carry the seal of a key of {code}: it was changed or damaged, its {OrganizationBackups.SealFile} is missing or of another backup, or the backup is of another installation of the cabinet.");
        }

        await (await BackupFolder.OpenPartAsync(folder, manifest.Parts, OrganizationBackups.DumpFile, cancellationToken)).DisposeAsync();
        await BackupFolder.CheckDumpAsync(folder, keys[own], manifest.BackupId, cancellationToken);
        var files = await BackupFolder.OpenPartAsync(folder, manifest.Parts, OrganizationBackups.FilesFile, cancellationToken);
        try
        {
            await BackupFolder.CheckFilesAsync(files, cancellationToken);
            return new OpenBackup(manifest, folder, new FileKeyRing(keys[own], keys.Where((_, index) => index != own)), files);
        }
        catch
        {
            await files.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Opens the dump, decrypted as it is read (its encryption names the backup, so no other dump opens in its place).
    /// </summary>
    /// <returns>The dump.</returns>
    public Stream OpenDump() => BackupFolder.OpenDump(Folder, Keys.Current, Manifest.BackupId);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => Files.DisposeAsync();
}
