using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The files of a world, with something happening to a document while one of them is opened.
/// </summary>
/// <param name="files">The files.</param>
internal sealed class MeanwhileStorage(IFileStorage files) : IFileStorage
{
    /// <summary>
    /// Gets or sets what happens right before a file is opened.
    /// </summary>
    public Func<Task>? BeforeOpening { get; set; }

    /// <summary>
    /// Gets or sets what happens once it is open.
    /// </summary>
    public Func<Task>? AfterOpening { get; set; }

    /// <inheritdoc />
    public Task<StoredBlob> SaveAsync(Stream content, string category, long maxSize, CancellationToken cancellationToken)
        => files.SaveAsync(content, category, maxSize, cancellationToken);

    /// <inheritdoc />
    public async Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        await (BeforeOpening?.Invoke() ?? Task.CompletedTask);
        var content = await files.OpenReadAsync(storageKey, cancellationToken);
        await (AfterOpening?.Invoke() ?? Task.CompletedTask);
        return content;
    }

    /// <inheritdoc />
    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken) => files.DeleteAsync(storageKey, cancellationToken);

    /// <inheritdoc />
    public IAsyncEnumerable<ListedFile> ListAsync(string category, string? after, CancellationToken cancellationToken)
        => files.ListAsync(category, after, cancellationToken);
}
