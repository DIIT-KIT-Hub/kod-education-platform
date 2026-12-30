using Microsoft.Extensions.Options;
using ODC.Platform.Shared.Files;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): measures the volume of the private folder, reads no file

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Measures the volume of <c>Storage:PrivateRoot</c> (<c>statvfs</c> on Unix, the drive on Windows) at every question: a
/// single system call. A volume that cannot be measured (a network path on Windows) counts as having room.
/// </summary>
/// <param name="options">The storage options.</param>
/// <param name="environment">The host environment (the root of relative storage paths).</param>
/// <param name="stores">Where the files are (null: the private folder): a bucket has no disk to measure, so it always has room.</param>
internal sealed class StorageSpace(IOptions<StorageOptions> options, IHostEnvironment environment, BlobStores? stores = null) : IStorageSpace
{
    /// <inheritdoc />
    public bool HasRoomFor(long size) => stores?.IsFolder == false || HasRoomToWork(size);

    /// <inheritdoc />
    public bool HasRoomToWork(long size)
    {
        var reserve = options.Value.AttachmentReserveMegabytes * 1024L * 1024;
        return reserve == 0 || MeasureFree() is not { } free || free - size >= reserve;
    }

    /// <summary>
    /// The free bytes of the volume for this account.
    /// </summary>
    /// <returns>The bytes, or <see langword="null"/> when they cannot be measured.</returns>
    private long? MeasureFree()
    {
        // The folder is created with the first file: until then its nearest existing parent is on the same volume.
        var folder = StorageOptions.RootOf(options.Value, environment);
        while (!Directory.Exists(folder))
        {
            if (Path.GetDirectoryName(folder) is not { } parent)
            {
                return null;
            }

            folder = parent;
        }

        try
        {
            return new DriveInfo(folder).AvailableFreeSpace;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
