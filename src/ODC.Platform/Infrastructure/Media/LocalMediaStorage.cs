using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Shared.Media;

namespace ODC.Platform.Infrastructure.Media;

/// <summary>
/// Stores image renditions in the store of the settings (<see cref="BlobStores"/>) under <c>platform/media/{last two hex digits}/{id}</c> (and <c>{id}.thumb</c>),
/// encrypted with the platform's key (<see cref="EncryptedFile"/>) and outside <c>wwwroot</c>: they are served only to
/// signed-in users. Paths are built from the identifier alone; the last digits are random in a UUID v7 (the first ones
/// are a timestamp), so the 256 folders fill evenly.
/// </summary>
internal sealed class LocalMediaStorage : IMediaStorage
{
    /// <summary>
    /// What the names of the images begin with.
    /// </summary>
    private const string Prefix = BlobNames.Platform + "media/";

    /// <summary>
    /// The end of the name of a thumbnail.
    /// </summary>
    private const string ThumbnailSuffix = ".thumb";

    /// <summary>
    /// Where the files are.
    /// </summary>
    private readonly BlobStores _stores;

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
    /// <param name="stores">Where the files are (null: the private folder).</param>
    public LocalMediaStorage(IOptions<StorageOptions> options, IHostEnvironment environment, FileKeys keys, BlobStores? stores = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        _stores = stores ?? BlobStores.OfFolder(options, environment);
        _keys = keys;
    }

    /// <inheritdoc />
    public async Task SaveAsync(Guid id, ProcessedImage image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);

        var key = await _keys.GetPlatformKeyAsync(cancellationToken);
        await WriteAsync(id, thumbnail: false, image.Main, key, cancellationToken);
        await WriteAsync(id, thumbnail: true, image.Thumbnail, key, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Stream?> OpenReadAsync(Guid id, bool thumbnail, CancellationToken cancellationToken)
    {
        if (await _stores.Current.OpenReadAsync(NameOf(id, thumbnail), cancellationToken) is not { } file)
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
    public void Delete(Guid id) => DeleteAsync(id, CancellationToken.None).GetAwaiter().GetResult();

    /// <inheritdoc />
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await _stores.Current.DeleteAsync(NameOf(id, thumbnail: false), cancellationToken);
        await _stores.Current.DeleteAsync(NameOf(id, thumbnail: true), cancellationToken);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<ListedImage> ListAsync(Guid? after, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The main rendition is named by the identifier alone and the thumbnail stands right after it, so an image is told
        // once, also one of which only the thumbnail is left. A temporary file is none.
        var last = after;
        await foreach (var file in _stores.Current.ListInOrderAsync(Prefix, after is { } seen ? NameOf(seen, thumbnail: true) : null, cancellationToken))
        {
            var name = file.Name[(file.Name.LastIndexOf('/') + 1)..];
            if (name.EndsWith(ThumbnailSuffix, StringComparison.Ordinal))
            {
                name = name[..^ThumbnailSuffix.Length];
            }

            if (Guid.TryParseExact(name, "N", out var id) && id != last)
            {
                last = id;
                yield return new ListedImage(id, file.ModifiedAt);
            }
        }
    }

    /// <summary>
    /// Returns what a rendition is stored as: its encryption is bound to it, so the file of one image (or its thumbnail)
    /// put in place of another's does not open.
    /// </summary>
    /// <param name="id">The image identifier.</param>
    /// <param name="thumbnail">Whether the thumbnail is meant.</param>
    /// <returns>The binding.</returns>
    private static string BindingOf(Guid id, bool thumbnail)
        => string.Create(CultureInfo.InvariantCulture, $"media/{id:N}{(thumbnail ? ThumbnailSuffix : string.Empty)}");

    /// <summary>
    /// Returns the name of a rendition's file.
    /// </summary>
    /// <param name="id">The image identifier.</param>
    /// <param name="thumbnail">Whether the thumbnail is meant.</param>
    /// <returns>The name in the store.</returns>
    private static string NameOf(Guid id, bool thumbnail)
    {
        var name = id.ToString("N", CultureInfo.InvariantCulture);
        return $"{Prefix}{name[^2..]}/{(thumbnail ? name + ThumbnailSuffix : name)}";
    }

    /// <summary>
    /// Writes a rendition; a reader never sees a half-written one.
    /// </summary>
    /// <param name="id">The image identifier.</param>
    /// <param name="thumbnail">Whether it is the thumbnail.</param>
    /// <param name="content">The content.</param>
    /// <param name="key">The platform's key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when written.</returns>
    private async Task WriteAsync(Guid id, bool thumbnail, byte[] content, byte[] key, CancellationToken cancellationToken)
    {
        var name = NameOf(id, thumbnail);
        var binding = BindingOf(id, thumbnail);
        await _stores.Current.WriteAsync(
            name,
            replace: true,
            async (target, token) =>
            {
                using var writer = EncryptedFile.Write(target, key, binding);
                await writer.WriteAsync(content, token);
                await writer.CompleteAsync(token);
            },
            cancellationToken);
        await _keys.EnsureCurrentAsync(_stores, name, binding, null, key, cancellationToken);
    }
}
