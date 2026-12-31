using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Shared.Media;

/// <summary>
/// Adds and removes uploaded images for the application services (no access checks of its own). Files and rows stay
/// consistent: files of a removed image are deleted only after the database change is saved, and files of a new image
/// are deleted again when saving fails.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="processor">The image processor.</param>
/// <param name="storage">The image storage.</param>
/// <param name="scan">Looks for malware in the uploads.</param>
public sealed class MediaLibrary(MasterDbContext db, IImageProcessor processor, IMediaStorage storage, IUploadScan scan)
{
    /// <summary>
    /// The images stored since the last save.
    /// </summary>
    private readonly List<Guid> _added = [];

    /// <summary>
    /// The images whose files are deleted after the next save.
    /// </summary>
    private readonly List<Guid> _removed = [];

    /// <summary>
    /// Gets the images (master database), e.g. to find those of a news article.
    /// </summary>
    public IQueryable<MediaFile> Files => db.MediaFiles;

    /// <summary>
    /// Optimizes and stores an uploaded image and tracks its new row (saved by <see cref="SaveChangesAsync"/>).
    /// </summary>
    /// <param name="file">The uploaded file.</param>
    /// <param name="purpose">What the image is used for.</param>
    /// <param name="ownerId">The uploading user.</param>
    /// <param name="crop">The part of the image chosen by the user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new image or a validation error.</returns>
    public async Task<Result<MediaFile>> AddAsync(FileUpload file, MediaPurpose purpose, Guid ownerId, ImageCrop? crop, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);

        // The processor reads the upload once it holds its place in the queue, never before (review R4-C01).
        if (file.Length > FileRules.MaxImageSize)
        {
            return Error.Validation(Texts.T("Зображення не може бути більшим за {0} МБ.", FileRules.MaxImageSize / 1024 / 1024));
        }

        if (await scan.RefuseAsync(file, purpose is MediaPurpose.Avatar ? "profile-photo" : "news-image", AuditTrail.Platform, cancellationToken) is { } refused)
        {
            return refused;
        }

        ProcessedImage? image;
        try
        {
            image = await processor.ProcessAsync(file.Content, file.Length, purpose, crop is { IsValid: true } ? crop : null, cancellationToken);
        }
        catch (ImageProcessingException exception)
        {
            return exception.ToError();
        }

        if (image is null)
        {
            return Error.Validation(Texts.T("Оберіть фото у форматі JPEG, PNG, WebP, AVIF або GIF."));
        }

        var media = new MediaFile(Guid.CreateVersion7(), purpose, ownerId, image.Size, image.Width, image.Height);
        await storage.SaveAsync(media.Id, image, cancellationToken);
        _added.Add(media.Id);
        db.MediaFiles.Add(media);
        return media;
    }

    /// <summary>
    /// Removes an image; its files are deleted after <see cref="SaveChangesAsync"/>.
    /// </summary>
    /// <param name="media">The tracked image.</param>
    public void Remove(MediaFile media)
    {
        ArgumentNullException.ThrowIfNull(media);
        db.MediaFiles.Remove(media);
        _removed.Add(media.Id);
    }

    /// <summary>
    /// Saves all pending changes of the unit of work, then deletes the files of removed images.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when saved.</returns>
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await DeleteFilesAsync(await FindUnsavedAsync());
            _added.Clear();
            _removed.Clear();
            throw;
        }

        await DeleteFilesAsync(_removed);
        _removed.Clear();
        _added.Clear();
    }

    /// <summary>
    /// The images of a failed save no row names: when the answer to a commit is lost, the save made again meets its own rows and
    /// looks like a failure (review R5-F02). When the check itself fails the files stay, for the cleanup.
    /// </summary>
    /// <returns>The images.</returns>
    private async Task<List<Guid>> FindUnsavedAsync()
    {
        try
        {
            var saved = _added.Count == 0 ? [] : await db.MediaFiles.Where(m => _added.Contains(m.Id)).Select(static m => m.Id).ToListAsync(CancellationToken.None);
            return [.. _added.Except(saved)];
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return [];
        }
    }

    /// <summary>
    /// Deletes the files of images no row names (the request may be cancelled already; they go all the same). What an
    /// object storage does not delete now, the cleanup of images without a row deletes a day later.
    /// </summary>
    /// <param name="images">The images.</param>
    /// <returns>A task.</returns>
    private async Task DeleteFilesAsync(List<Guid> images)
    {
        foreach (var id in images)
        {
            try
            {
                await storage.DeleteAsync(id, CancellationToken.None);
            }
            catch (StorageUnavailableException)
            {
                // The database has decided already: the answer is not about these files.
            }
        }
    }
}
