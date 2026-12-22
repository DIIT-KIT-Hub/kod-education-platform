using System.Globalization;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Shared.Media;

namespace ODC.Platform.Infrastructure.Media;

/// <summary>
/// Stores image renditions under <c>{PrivateRoot}/platform/media/{last two hex digits}/{id}</c> (and <c>{id}.thumb</c>),
/// encrypted with the platform's key (<see cref="EncryptedFile"/>) and outside <c>wwwroot</c>: they are served only to
/// signed-in users. Paths are built from the identifier alone; the last digits are random in a UUID v7 (the first ones
/// are a timestamp), so the 256 folders fill evenly.
/// </summary>
internal sealed class LocalMediaStorage : IMediaStorage
{
    /// <summary>
    /// The absolute media folder.
    /// </summary>
    private readonly string _root;

    /// <summary>
    /// The keys of the files.
    /// </summary>
    private readonly FileKeys _keys;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalMediaStorage"/> class.
    /// </summary>
    /// <param name="options">The storage options.</param>
    /// <param name="environment">The host environment.</param>
    /// <param name="keys">The keys of the files.</param>
    public LocalMediaStorage(IOptions<StorageOptions> options, IHostEnvironment environment, FileKeys keys)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        _root = Path.Combine(StorageOptions.PlatformFolder(StorageOptions.RootOf(options.Value, environment)), "media");
        _keys = keys;
    }

    /// <inheritdoc />
    public async Task SaveAsync(Guid id, ProcessedImage image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);

        var key = await _keys.GetPlatformKeyAsync(cancellationToken);
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(id, thumbnail: false))!);
        await WriteAsync(PathOf(id, thumbnail: false), image.Main, key, BindingOf(id, thumbnail: false), cancellationToken);
        await WriteAsync(PathOf(id, thumbnail: true), image.Thumbnail, key, BindingOf(id, thumbnail: true), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Stream?> OpenReadAsync(Guid id, bool thumbnail, CancellationToken cancellationToken)
    {
        FileStream file;
        try
        {
            file = new FileStream(PathOf(id, thumbnail), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 16384, FileOptions.Asynchronous | FileOptions.RandomAccess);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        try
        {
            return EncryptedFile.Read(file, await _keys.PlatformRingForAsync(file, cancellationToken), BindingOf(id, thumbnail));
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public void Delete(Guid id)
    {
        // File.Delete ignores a missing file but not a missing folder (an image whose files were never written).
        var main = PathOf(id, thumbnail: false);
        if (Directory.Exists(Path.GetDirectoryName(main)))
        {
            FileKeyRotation.DeleteFile(main);
            FileKeyRotation.DeleteFile(PathOf(id, thumbnail: true));
        }
    }

    /// <inheritdoc />
    public IEnumerable<Guid> ListWrittenBefore(DateTimeOffset before)
    {
        if (!Directory.Exists(_root))
        {
            yield break;
        }

        // The main rendition is named by the identifier alone (the thumbnail ends with ".thumb", a temporary file with ".tmp").
        foreach (var path in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(path);
            if (name.Length == 32 && Guid.TryParseExact(name, "N", out var id) && File.GetLastWriteTimeUtc(path) < before.UtcDateTime)
            {
                yield return id;
            }
        }
    }

    /// <summary>
    /// Writes a file through a temporary name, so a reader never sees a half-written image.
    /// </summary>
    /// <param name="path">The target path.</param>
    /// <param name="content">The content.</param>
    /// <param name="key">The platform's key.</param>
    /// <param name="binding">What the file is stored as (<see cref="BindingOf"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when written.</returns>
    private static async Task WriteAsync(string path, byte[] content, byte[] key, string binding, CancellationToken cancellationToken)
    {
        var temporary = path + ".tmp";
        await using (var target = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 16384, FileOptions.Asynchronous))
        {
            using var writer = EncryptedFile.Write(target, key, binding);
            await writer.WriteAsync(content, cancellationToken);
            await writer.CompleteAsync(cancellationToken);
        }

        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>
    /// Returns what a rendition is stored as: its encryption is bound to it, so the file of one image (or its thumbnail)
    /// put in place of another's does not open.
    /// </summary>
    /// <param name="id">The image identifier.</param>
    /// <param name="thumbnail">Whether the thumbnail is meant.</param>
    /// <returns>The binding.</returns>
    private static string BindingOf(Guid id, bool thumbnail)
        => string.Create(CultureInfo.InvariantCulture, $"media/{id:N}{(thumbnail ? ".thumb" : string.Empty)}");

    /// <summary>
    /// Returns the path of a rendition.
    /// </summary>
    /// <param name="id">The image identifier.</param>
    /// <param name="thumbnail">Whether the thumbnail is meant.</param>
    /// <returns>The absolute path.</returns>
    private string PathOf(Guid id, bool thumbnail)
    {
        var name = id.ToString("N", CultureInfo.InvariantCulture);
        return Path.Combine(_root, name[^2..], thumbnail ? $"{name}.thumb" : name);
    }
}
