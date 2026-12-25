using System.Collections.Concurrent;
using System.Security.Cryptography;
using ODC.Platform.Infrastructure.Tenancy.Databases;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Copies every stored file from the folder to the object storage or back (the operator's
/// <c>storage copy --to s3|folder [--verify]</c>), as it is: encrypted, under the same name. It changes no setting and
/// deletes nothing. Run again, it copies what is missing or differs: a file is the same when its size and its beginning
/// are — the beginning holds a random salt, new each time a file is written.
/// </summary>
/// <param name="stores">Both stores.</param>
public sealed class StorageCopy(BlobStores stores)
{
    /// <summary>
    /// How many files are copied at once.
    /// </summary>
    private const int Parallelism = 8;

    /// <summary>
    /// How much of a file's beginning is compared (the header of <see cref="EncryptedFile"/>, the salt in it).
    /// </summary>
    private const int BeginningSize = 28;

    /// <summary>
    /// The folders of the private root that hold the files.
    /// </summary>
    private static readonly string[] CopiedFolders = ["orgs", "platform"];

    /// <summary>
    /// Copies the files.
    /// </summary>
    /// <param name="toObjects">Whether to the object storage (else to the folder).</param>
    /// <param name="verify">Whether every file is read back whole from both and compared.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="InvalidOperationException">When the object storage is not configured, or a restore is unfinished in
    /// either store: its marker belongs to the store it was begun in.</exception>
    public async Task<StorageCopyReport> CopyAsync(bool toObjects, bool verify, CancellationToken cancellationToken)
    {
        IBlobStore source = toObjects ? stores.Folder : stores.S3;
        IBlobStore target = toObjects ? stores.S3 : stores.Folder;
        var known = await ListAsync(target, cancellationToken);
        var files = await ListAsync(source, cancellationToken);
        ConcurrentBag<string> failures = [];
        var copied = 0;
        var present = 0;
        var verified = 0;
        await Parallel.ForEachAsync(files, new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken }, async (file, token) =>
        {
            try
            {
                if (known.TryGetValue(file.Key, out var size) && size == file.Value && await BeginsAlikeAsync(source, target, file.Key, token))
                {
                    Interlocked.Increment(ref present);
                }
                else if (await CopyFileAsync(source, target, file.Key, token))
                {
                    Interlocked.Increment(ref copied);
                }
                else
                {
                    // Deleted since it was listed.
                    return;
                }

                if (verify)
                {
                    var original = await DigestAsync(source, file.Key, token);
                    var copy = await DigestAsync(target, file.Key, token);
                    if (!CryptographicOperations.FixedTimeEquals(original, copy))
                    {
                        throw new CryptographicException("The copy is not the same as the file.");
                    }

                    Interlocked.Increment(ref verified);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
            {
                failures.Add($"{file.Key}: {exception.Message}");
            }
        });
        if (!toObjects)
        {
            // On the disk before the operator relies on them.
            foreach (var folder in CopiedFolders.Select(name => Path.Combine(stores.Folder.Root, name)).Where(Directory.Exists))
            {
                DurableMoves.SyncTree(folder);
            }
        }

        return new StorageCopyReport(
            copied,
            present,
            verified,
            [.. known.Keys.Where(name => !files.ContainsKey(name)).Order(StringComparer.Ordinal)],
            [.. failures.Order(StringComparer.Ordinal)]);
    }

    /// <summary>
    /// Lists the files of a store: those of the organizations and of the platform, neither temporary ones nor what a
    /// restore or a lost key put aside.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their sizes by name.</returns>
    private static async Task<Dictionary<string, long>> ListAsync(IBlobStore store, CancellationToken cancellationToken)
    {
        if (await store.FindAsync(PlatformRestoreCompletion.MarkerObject, cancellationToken) is not null)
        {
            throw new InvalidOperationException("A restore of the platform is not finished: start the cabinet, which finishes it, then copy.");
        }

        Dictionary<string, long> files = new(StringComparer.Ordinal);
        await foreach (var file in store.ListAsync("orgs/", cancellationToken))
        {
            var parts = file.Name.Split('/', 3);
            if (parts.Length == 2 && parts[1].EndsWith(OrganizationBackups.RestoringSuffix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"A restore of an organization is not finished ({file.Name}): start the cabinet, which finishes it, then copy.");
            }

            if (parts.Length == 3 && Guid.TryParseExact(parts[1], "N", out _) && !BlobNames.IsTemporary(file.Name))
            {
                files[file.Name] = file.Size;
            }
        }

        await foreach (var file in store.ListAsync(BlobNames.Platform, cancellationToken))
        {
            if (!BlobNames.IsTemporary(file.Name))
            {
                files[file.Name] = file.Size;
            }
        }

        return files;
    }

    /// <summary>
    /// Copies one file.
    /// </summary>
    /// <param name="source">Where it is.</param>
    /// <param name="target">Where it goes.</param>
    /// <param name="name">Its name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when it is gone.</returns>
    private static async Task<bool> CopyFileAsync(IBlobStore source, IBlobStore target, string name, CancellationToken cancellationToken)
    {
        await using var content = await source.OpenReadAsync(name, cancellationToken);
        if (content is null)
        {
            return false;
        }

        await target.WriteAsync(name, replace: true, content.CopyToAsync, cancellationToken);
        if ((await target.FindAsync(name, cancellationToken))?.Size != content.Length)
        {
            throw new IOException("The copy does not have the size of the file.");
        }

        return true;
    }

    /// <summary>
    /// Whether a file begins alike in both stores.
    /// </summary>
    /// <param name="source">A store.</param>
    /// <param name="target">The other one.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private static async Task<bool> BeginsAlikeAsync(IBlobStore source, IBlobStore target, string name, CancellationToken cancellationToken)
    {
        var first = await ReadBeginningAsync(source, name, cancellationToken);
        var second = await ReadBeginningAsync(target, name, cancellationToken);
        return first.AsSpan().SequenceEqual(second);
    }

    /// <summary>
    /// Reads the beginning of a file.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes (none for a missing file).</returns>
    private static async Task<byte[]> ReadBeginningAsync(IBlobStore store, string name, CancellationToken cancellationToken)
    {
        var beginning = new byte[BeginningSize];
        if (store is S3BlobStore objects)
        {
            // A request for these bytes alone.
            var read = await objects.ReadRangeAsync(name, 0, beginning, null, cancellationToken);
            return beginning[..read.Count];
        }

        await using var content = await store.OpenReadAsync(name, cancellationToken);
        return content is null ? [] : beginning[..await content.ReadAtLeastAsync(beginning, beginning.Length, throwOnEndOfStream: false, cancellationToken)];
    }

    /// <summary>
    /// The digest of a whole file as it is stored.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its SHA-256.</returns>
    private static async Task<byte[]> DigestAsync(IBlobStore store, string name, CancellationToken cancellationToken)
    {
        await using var content = await store.OpenReadAsync(name, cancellationToken) ?? throw new FileNotFoundException("The stored file does not exist.", name);
        return await SHA256.HashDataAsync(content, cancellationToken);
    }
}
