using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Jobs;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The files of a backup folder (an organization's or the platform's): how they are written durably, listed with their
/// sizes and digests, and opened only as they were listed (audit finding DB-10).
/// </summary>
internal static class BackupFolder
{
    /// <summary>
    /// The largest manifest read (it lists two files).
    /// </summary>
    private const int MaxManifestSize = 1024 * 1024;

    /// <summary>
    /// Gets the JSON settings of the manifests.
    /// </summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// What the dump of a backup is encrypted for: the backup, so the dump of another one does not open in its place.
    /// </summary>
    /// <param name="backup">The backup's identifier.</param>
    /// <returns>The binding.</returns>
    public static string DumpBinding(Guid backup) => $"{OrganizationBackups.DumpFile}:{backup:N}";

    /// <summary>
    /// The seal of a manifest: an HMAC-SHA256 of its bytes with a key derived from the backup's key and its identifier.
    /// </summary>
    /// <param name="key">The key of the backup.</param>
    /// <param name="backup">The backup's identifier.</param>
    /// <param name="manifest">The manifest's bytes.</param>
    /// <returns>The seal.</returns>
    public static byte[] SealOf(byte[] key, Guid backup, ReadOnlySpan<byte> manifest)
    {
        var derived = HKDF.DeriveKey(HashAlgorithmName.SHA256, key, 32, backup.ToByteArray(bigEndian: true), "odc-backup-manifest"u8.ToArray());
        try
        {
            return HMACSHA256.HashData(derived, manifest);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(derived);
        }
    }

    /// <summary>
    /// Writes a small file and flushes it to the disk.
    /// </summary>
    /// <param name="path">The file (new).</param>
    /// <param name="content">Its bytes.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task WriteAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
        await target.WriteAsync(content, cancellationToken);
        await target.FlushAsync(cancellationToken);
        target.Flush(flushToDisk: true);
    }

    /// <summary>
    /// Packs a folder of files that are encrypted already: stored, not compressed. The cabinet keeps working during a
    /// backup, so the files are taken after the dump: a row of the dump finds its file unless the file was deleted in
    /// between (its row went with it then, or the file was no longer used), and such a file is simply left out instead of
    /// failing the whole backup (review M14). A file written after the dump is kept as an extra, one still being written
    /// under a temporary name is not.
    /// </summary>
    /// <param name="folder">The folder (may be missing: an empty archive).</param>
    /// <param name="target">The archive (new).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task PackAsync(string folder, string target, CancellationToken cancellationToken)
    {
        await using var zip = new FileStream(target, FileMode.CreateNew);
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            IEnumerable<string> files = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories) : [];
            foreach (var file in files.Where(static file => !file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)))
            {
                var name = Path.GetRelativePath(folder, file).Replace('\\', '/');
                if (JobFileReferences.IsOwn(name))
                {
                    continue;
                }

                try
                {
                    await archive.CreateEntryFromFileAsync(file, name, CompressionLevel.NoCompression, cancellationToken);
                }
                catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
                {
                    // Deleted after it was listed: not part of the cabinet any more.
                }
            }
        }

        zip.Flush(flushToDisk: true);
    }

    /// <summary>
    /// Packs the files of an owner out of an object storage, as <see cref="PackAsync"/> packs a folder: the same names and
    /// bytes, so either store restores the backup of the other (the files of the jobs are left out of both). Each object is brought whole into a file beside the archive
    /// before its entry begins, so one deleted meanwhile leaves no half of an entry.
    /// </summary>
    /// <param name="objects">The object storage.</param>
    /// <param name="prefix">What the names of the owner's files begin with.</param>
    /// <param name="target">The archive (new).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task PackObjectsAsync(S3BlobStore objects, string prefix, string target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(objects);
        await using var zip = new FileStream(target, FileMode.CreateNew);
        await using var part = new FileStream(target + BlobNames.TemporarySuffix, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            await foreach (var file in objects.ListAsync(prefix, cancellationToken))
            {
                if (BlobNames.IsTemporary(file.Name) || JobFileReferences.IsOwn(file.Name[prefix.Length..]) || !await objects.DownloadAsync(file.Name, part, cancellationToken))
                {
                    continue;
                }

                await using var entry = await archive.CreateEntry(file.Name[prefix.Length..], CompressionLevel.NoCompression).OpenAsync(cancellationToken);
                await part.CopyToAsync(entry, cancellationToken);
            }
        }

        zip.Flush(flushToDisk: true);
    }

    /// <summary>
    /// Describes a written file for the manifest, read back from the disk.
    /// </summary>
    /// <param name="folder">The backup folder.</param>
    /// <param name="name">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its size and digest.</returns>
    public static async Task<BackupPart> DescribeAsync(string folder, string name, CancellationToken cancellationToken)
    {
        await using var file = new FileStream(Path.Combine(folder, name), FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
        var digest = await SHA256.HashDataAsync(file, cancellationToken);
        return new BackupPart(name, file.Length, Convert.ToHexStringLower(digest));
    }

    /// <summary>
    /// Reads the bytes of a manifest and its format before anything in it is trusted.
    /// </summary>
    /// <param name="folder">The backup folder.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes and the format.</returns>
    /// <exception cref="InvalidOperationException">When there is no manifest, or none the cabinet reads.</exception>
    public static async Task<(byte[] Content, int Format)> ReadManifestAsync(string folder, CancellationToken cancellationToken)
    {
        var file = new FileInfo(Path.Combine(folder, OrganizationBackups.ManifestFile));
        if (!file.Exists)
        {
            throw new InvalidOperationException($"There is no backup in {folder}: it has no {OrganizationBackups.ManifestFile} (a folder that ends with {OrganizationBackups.TemporarySuffix} is an interrupted backup).");
        }

        if (file.Length > MaxManifestSize)
        {
            throw new InvalidOperationException("The manifest of the backup is too large to be one.");
        }

        var content = await File.ReadAllBytesAsync(file.FullName, cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(content);
            return (content, document.RootElement.GetProperty("format").GetInt32());
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidOperationException("The manifest of the backup does not read.", exception);
        }
    }

    /// <summary>
    /// Opens a file of a backup as its (authenticated) manifest lists it: of that size and digest. The handle returned is
    /// the one that was read, so what is used is what was checked.
    /// </summary>
    /// <param name="folder">The backup folder.</param>
    /// <param name="parts">The files the manifest lists.</param>
    /// <param name="name">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, at its start.</returns>
    /// <exception cref="InvalidOperationException">When the file is not the one the backup was written with.</exception>
    public static async Task<FileStream> OpenPartAsync(string folder, IReadOnlyList<BackupPart> parts, string name, CancellationToken cancellationToken)
    {
        var listed = parts.SingleOrDefault(part => part.Name == name) ?? throw new InvalidOperationException($"The manifest of the backup does not list {name}.");
        var file = new FileStream(Path.Combine(folder, name), FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
        try
        {
            if (file.Length != listed.Size || Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancellationToken)) != listed.Sha256)
            {
                throw new InvalidOperationException($"{name} is not the file this backup was written with: it is damaged, or of another backup.");
            }

            file.Position = 0;
            return file;
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Reads the whole dump: every chunk is decrypted and authenticated (another key or a damaged file stops here).
    /// </summary>
    /// <param name="folder">The backup folder.</param>
    /// <param name="key">The key of the backup.</param>
    /// <param name="backup">The backup's identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task CheckDumpAsync(string folder, byte[] key, Guid backup, CancellationToken cancellationToken)
    {
        await using var dump = OpenDump(folder, key, backup);
        await dump.CopyToAsync(Stream.Null, cancellationToken);
    }

    /// <summary>
    /// Opens the dump of a backup, decrypted as it is read.
    /// </summary>
    /// <param name="folder">The backup folder.</param>
    /// <param name="key">The key of the backup.</param>
    /// <param name="backup">The backup's identifier.</param>
    /// <returns>The dump.</returns>
    public static Stream OpenDump(string folder, byte[] key, Guid backup)
        => EncryptedFile.Read(new FileStream(Path.Combine(folder, OrganizationBackups.DumpFile), FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous), key, DumpBinding(backup));

    /// <summary>
    /// Reads every entry of the packed files through (its checksum) with a safe name.
    /// </summary>
    /// <param name="zip">The archive (left open, put back to its start).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task CheckFilesAsync(FileStream zip, CancellationToken cancellationToken)
    {
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true))
        {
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

        zip.Position = 0;
    }
}
