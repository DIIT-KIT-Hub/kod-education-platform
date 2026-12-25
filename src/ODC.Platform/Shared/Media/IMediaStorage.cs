namespace ODC.Platform.Shared.Media;

/// <summary>
/// Stores the renditions of uploaded images (<see cref="Domain.Media.MediaFile"/>). Files are immutable and addressed by the image identifier.
/// </summary>
public interface IMediaStorage
{
    /// <summary>
    /// Saves both renditions.
    /// </summary>
    /// <param name="id">The image identifier.</param>
    /// <param name="image">The renditions.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when saved.</returns>
    Task SaveAsync(Guid id, ProcessedImage image, CancellationToken cancellationToken);

    /// <summary>
    /// Opens a rendition for reading.
    /// </summary>
    /// <param name="id">The image identifier.</param>
    /// <param name="thumbnail">Whether to open the thumbnail rather than the main rendition.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stream, or <see langword="null"/> when the image does not exist.</returns>
    Task<Stream?> OpenReadAsync(Guid id, bool thumbnail, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes both renditions (missing files are ignored).
    /// </summary>
    /// <param name="id">The image identifier.</param>
    void Delete(Guid id);

    /// <summary>
    /// Lists the images whose files were written before a time (the cleanup compares them with the rows and deletes
    /// the files of images that have none: a save that failed after the files were written).
    /// </summary>
    /// <param name="before">The time.</param>
    /// <returns>The image identifiers.</returns>
    IEnumerable<Guid> ListWrittenBefore(DateTimeOffset before);

    /// <summary>
    /// Deletes both renditions without blocking a thread (a storage over the network).
    /// </summary>
    /// <param name="id">The image identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        Delete(id);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Lists the images whose files were written before a time without blocking a thread (<see cref="ListWrittenBefore"/>).
    /// </summary>
    /// <param name="before">The time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The image identifiers.</returns>
    IAsyncEnumerable<Guid> ListWrittenBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken)
        => ListWrittenBefore(before).ToAsyncEnumerable();
}
