namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Where the encrypted files are kept: named sequences of bytes and nothing more. What is in them (<see cref="EncryptedFile"/>),
/// whose key they have and what they are called is decided above, once for every store.
/// </summary>
internal interface IBlobStore
{
    /// <summary>
    /// Writes a file. It gets its name only when it is whole: a failure or a cancellation leaves nothing under it (or the
    /// file it was to replace).
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="replace">Whether a file of that name is replaced.</param>
    /// <param name="write">Writes the content into the stream it is given.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task WriteAsync(string name, bool replace, Func<Stream, CancellationToken, Task> write, CancellationToken cancellationToken);

    /// <summary>
    /// Opens a file for reading; seekable, so a part is read without the rest.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or <see langword="null"/> when there is none.</returns>
    Task<Stream?> OpenReadAsync(string name, CancellationToken cancellationToken);

    /// <summary>
    /// Looks a file up without reading it.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its size and time, or <see langword="null"/> when there is none.</returns>
    Task<BlobInfo?> FindAsync(string name, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a file for good, with the copy a change of the key may be making of it; a missing one is no failure.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task DeleteAsync(string name, CancellationToken cancellationToken);

    /// <summary>
    /// Copies a file over another name.
    /// </summary>
    /// <param name="source">The file.</param>
    /// <param name="target">The other name (replaced).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="FileNotFoundException">When the file is missing.</exception>
    Task CopyAsync(string source, string target, CancellationToken cancellationToken);

    /// <summary>
    /// Lists the files whose names begin with a prefix, temporary ones too.
    /// </summary>
    /// <param name="prefix">The prefix: empty, or ending with a slash.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files, in no promised order.</returns>
    IAsyncEnumerable<BlobInfo> ListAsync(string prefix, CancellationToken cancellationToken);

    /// <summary>
    /// Lists the files whose names begin with a prefix in the ordinal order of their names, temporary ones too, so a walk
    /// through a storage of any size may stop anywhere and go on later from the last name it saw.
    /// </summary>
    /// <param name="prefix">The prefix: empty, or ending with a slash.</param>
    /// <param name="after">Only names after this one (null: from the first).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files.</returns>
    /// <exception cref="IOException">When the store does not list in that order: files would be passed over without a word.</exception>
    IAsyncEnumerable<BlobInfo> ListInOrderAsync(string prefix, string? after, CancellationToken cancellationToken);
}
