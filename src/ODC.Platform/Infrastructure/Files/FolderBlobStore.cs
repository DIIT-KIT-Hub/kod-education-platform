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
}
