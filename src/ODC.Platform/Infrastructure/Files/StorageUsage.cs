using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): adds up the sizes of the organizations' folders

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// How much the files of an organization take (read-only: it opens no file, it only adds up their sizes).
/// </summary>
/// <param name="options">The storage options.</param>
/// <param name="environment">The host environment (the root of relative storage paths).</param>
/// <param name="stores">Where the files are (null: the private folder).</param>
public sealed class StorageUsage(IOptions<StorageOptions> options, IHostEnvironment environment, BlobStores? stores = null)
{
    /// <summary>
    /// How long the sum of an object storage is used again: it takes a request per thousand objects.
    /// </summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The last sums of the object storage, with the moment each was made (<see cref="Environment.TickCount64"/>).
    /// </summary>
    private readonly ConcurrentDictionary<Guid, (long Size, int Count, long At)> _sums = new();

    /// <summary>
    /// Adds up the files of an organization, wherever they are.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their size in bytes (encrypted) and their number, up to five minutes old for an object storage; zero when it does not answer.</returns>
    public async Task<(long Size, int Count)> OfAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        if (stores?.Objects is not { } objects)
        {
            return Of(organizationId);
        }

        if (_sums.TryGetValue(organizationId, out var known) && Environment.TickCount64 - known.At < Lifetime.TotalMilliseconds)
        {
            return (known.Size, known.Count);
        }

        try
        {
            long size = 0;
            var count = 0;
            await foreach (var file in objects.ListAsync(BlobNames.PrefixOf(organizationId), cancellationToken))
            {
                size += file.Size;
                count++;
            }

            _sums[organizationId] = (size, count, Environment.TickCount64);
            return (size, count);
        }
        catch (IOException)
        {
            return (0, 0);
        }
    }

    /// <summary>
    /// Adds up the files in an organization's folder.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <returns>Their size in bytes (encrypted) and their number; zero when the folder is missing or unreadable.</returns>
    public (long Size, int Count) Of(Guid organizationId)
    {
        var folder = StorageOptions.OrganizationFolder(StorageOptions.RootOf(options.Value, environment), organizationId);
        if (!Directory.Exists(folder))
        {
            return (0, 0);
        }

        try
        {
            long size = 0;
            var count = 0;
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories))
            {
                size += file.Length;
                count++;
            }

            return (size, count);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return (0, 0);
        }
    }
}
