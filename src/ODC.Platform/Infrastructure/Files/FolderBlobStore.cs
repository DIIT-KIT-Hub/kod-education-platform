using System.Runtime.CompilerServices;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The files in a folder (<c>Storage:PrivateRoot</c>), a name being a relative path. A file is written under a temporary
/// name and renamed when complete, so a crash never leaves a truncated one; a stale temporary file is swept by the
/// cleanup of the storage.
/// </summary>
/// <param name="root">The absolute root folder.</param>
internal sealed class FolderBlobStore(string root) : IBlobStore
{
    /// <summary>
    /// The size of a file's buffer.
    /// </summary>
    private const int BufferSize = 81920;

    /// <summary>
    /// Gets the absolute root folder.
    /// </summary>
    public string Root => root;

    /// <summary>
    /// The path of a file.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The absolute path, always under the root.</returns>
    public string PathOf(string name)
    {
        var path = Path.GetFullPath(Path.Combine(root, name));
        return path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? path
            : throw new ArgumentException("The name leads out of the storage.", nameof(name));
    }

    /// <inheritdoc />
    public async Task WriteAsync(string name, bool replace, Func<Stream, CancellationToken, Task> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        var path = PathOf(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + BlobNames.TemporarySuffix;
        try
        {
            await using (var target = new FileStream(temporary, replace ? FileMode.Create : FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous))
            {
                await write(target, cancellationToken);
            }

            File.Move(temporary, path, replace);
        }
        catch when (!replace)
        {
            File.Delete(temporary);
            throw;
        }
    }

    /// <inheritdoc />
    public Task<Stream?> OpenReadAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            // A reader keeps the file it opened while the file is written again with another key or deleted.
            return Task.FromResult<Stream?>(new FileStream(PathOf(name), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, BufferSize, FileOptions.Asynchronous | FileOptions.RandomAccess));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return Task.FromResult<Stream?>(null);
        }
    }

    /// <inheritdoc />
    public Task<BlobInfo?> FindAsync(string name, CancellationToken cancellationToken)
    {
        var file = new FileInfo(PathOf(name));
        return Task.FromResult(file.Exists ? new BlobInfo(name, file.Length, new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero)) : null);
    }

    /// <inheritdoc />
    public Task DeleteAsync(string name, CancellationToken cancellationToken)
    {
        FileKeyRotation.DeleteFile(PathOf(name));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task CopyAsync(string source, string target, CancellationToken cancellationToken)
    {
        await using var content = await OpenReadAsync(source, cancellationToken) ?? throw new FileNotFoundException("The stored file does not exist.", source);
        await WriteAsync(target, replace: true, content.CopyToAsync, cancellationToken);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<BlobInfo> ListAsync(string prefix, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        var folder = prefix.Length == 0 ? root : PathOf(prefix);
        if (!Directory.Exists(folder))
        {
            yield break;
        }

        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // One deleted since the folder was read is left out.
            if (file.Exists)
            {
                yield return new BlobInfo(Path.GetRelativePath(root, file.FullName).Replace('\\', '/'), file.Length, new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero));
            }
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<BlobInfo> ListInOrderAsync(string prefix, string? after, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        foreach (var file in InOrder(new DirectoryInfo(prefix.Length == 0 ? root : PathOf(prefix)), prefix, after))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return file;
        }
    }

    /// <summary>
    /// Goes through a folder in the order of the whole names. Only one folder of each level is in memory at a time.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="prefix">What the names in it begin with (empty, or ending with a slash).</param>
    /// <param name="after">Only names after this one.</param>
    /// <returns>The files.</returns>
    private static IEnumerable<BlobInfo> InOrder(DirectoryInfo folder, string prefix, string? after)
    {
        foreach (var (name, entry) in EntriesOf(folder, prefix, after))
        {
            if (entry is DirectoryInfo inner)
            {
                foreach (var file in InOrder(inner, name, after))
                {
                    yield return file;
                }
            }
            else if (Describe(name, (FileInfo)entry) is { } described)
            {
                yield return described;
            }
        }
    }

    /// <summary>
    /// Describes a file of a list read a while ago: on Linux its size is asked only now.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <param name="file">The file.</param>
    /// <returns>The description, or <see langword="null"/> when the file was deleted meanwhile.</returns>
    private static BlobInfo? Describe(string name, FileInfo file)
    {
        try
        {
            return new BlobInfo(name, file.Length, new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero));
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the entries of a folder that may hold names after another one. A folder counts with the slash its files' names
    /// have there, or it would stand elsewhere among the files than its content does.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="prefix">What the names in it begin with.</param>
    /// <param name="after">The other name (null: every entry).</param>
    /// <returns>The entries in order; none when the folder is missing.</returns>
    private static List<(string Name, FileSystemInfo Entry)> EntriesOf(DirectoryInfo folder, string prefix, string? after)
    {
        try
        {
            var entries = folder.EnumerateFileSystemInfos()
                .Select(entry => (Name: prefix + entry.Name + (entry is DirectoryInfo ? "/" : string.Empty), Entry: entry))
                .Where(entry => after is null
                    || string.CompareOrdinal(entry.Name, after) > 0
                    || (entry.Entry is DirectoryInfo && after.StartsWith(entry.Name, StringComparison.Ordinal)))
                .ToList();
            entries.Sort(static (first, second) => string.CompareOrdinal(first.Name, second.Name));
            return entries;
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
    }
}
