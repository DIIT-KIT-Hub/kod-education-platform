using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Attachments.Services;

/// <summary>
/// Checks and stores the files of a chat or request message in the private storage: photos are optimized to AVIF with a
/// thumbnail (metadata stripped), other files of the allow-list (<see cref="AttachmentRules.FileTypes"/>) are stored as
/// they are and always downloaded. The content of every file must match its extension (<see cref="FileSignatures"/>). A
/// photo the server cannot encode again is refused, never kept as it came: it would tell every reader where it was taken
/// (review R3-C05).
/// </summary>
/// <param name="images">Optimizes photos.</param>
/// <param name="files">The private file storage.</param>
/// <param name="space">Whether the disk has room for attachments.</param>
/// <param name="scan">Looks for malware in the files.</param>
internal sealed class AttachmentStore(IImageProcessor images, IFileStorage files, IStorageSpace space, UploadScan scan)
{
    /// <summary>
    /// Checks and stores the files of a message.
    /// </summary>
    /// <param name="uploads">The uploaded files.</param>
    /// <param name="category">The storage folder.</param>
    /// <param name="trail">The audit trail of the place the message goes to.</param>
    /// <param name="maxCount">The largest number of files of one message.</param>
    /// <param name="notAllowed">The error text of a file type that is not allowed (the extension is its value).</param>
    /// <param name="stored">Collects the keys of the stored files (deleted again when the message is not saved).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stored files.</returns>
    public async Task<Result<IReadOnlyList<StoredAttachment>>> StoreAsync(
        IReadOnlyList<FileUpload> uploads,
        string category,
        AuditTrail trail,
        int maxCount,
        Func<string, string> notAllowed,
        List<string> stored,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uploads);
        ArgumentNullException.ThrowIfNull(notAllowed);
        ArgumentNullException.ThrowIfNull(stored);
        if (uploads.Count > maxCount)
        {
            return Error.Validation(Texts.T("До повідомлення можна додати не більше {0} файлів.", maxCount));
        }

        if (uploads.Sum(static f => f.Length) > AttachmentRules.MaxMessageSize)
        {
            return Error.Validation(Texts.T("Файли одного повідомлення не можуть бути більшими за {0} МБ разом.", AttachmentRules.MaxMessageSize / 1024 / 1024));
        }

        // The last of the disk belongs to the documents and signatures of every organization (audit RATE-01).
        if (uploads.Count > 0 && !space.HasRoomFor(uploads.Sum(static f => f.Length)))
        {
            return new Error("storage_low", Texts.T("На сервері закінчується місце, тому файли зараз не приймаються. Надішліть повідомлення без файлів або спробуйте пізніше."), ErrorType.Unavailable);
        }

        var attachments = new List<StoredAttachment>();
        foreach (var upload in uploads)
        {
            var type = AttachmentRules.ResolveFileType(upload.FileName);
            if (type is null)
            {
                return Error.Validation(notAllowed(Path.GetExtension(upload.FileName)));
            }

            if (upload.Length > AttachmentRules.MaxFileSize)
            {
                return Error.Validation(Texts.T("Розмір файлу перевищує {0} МБ.", AttachmentRules.MaxFileSize / 1024 / 1024));
            }

            if (!await FileSignatures.MatchesAsync(upload.Content, upload.FileName, cancellationToken))
            {
                return FileSignatures.Mismatch(upload.FileName);
            }

            if (await scan.RefuseAsync(upload, category, trail, cancellationToken) is { } refused)
            {
                return refused;
            }

            // A photo of any size a message takes is encoded again, which also drops where and when it was taken (audit WEB-10).
            if (AttachmentRules.PhotoExtensions.Contains(Path.GetExtension(upload.FileName)))
            {
                // The processor reads the photo once it holds its place in the queue, never before (review R4-C01).
                ProcessedImage? photo;
                try
                {
                    photo = await images.ProcessAsync(upload.Content, upload.Length, MediaPurpose.Chat, crop: null, cancellationToken);
                }
                catch (ImageProcessingException exception)
                {
                    // A message takes several files: the refusal says which of them it is (review R3-D04).
                    return exception.ToError(upload.FileName);
                }

                if (photo is null)
                {
                    return Error.Validation(Texts.T("Не вдалося прочитати фото «{0}». Збережіть його ще раз як JPEG або PNG і додайте знову.", upload.FileName), "photo_unreadable");
                }

                var main = await files.SaveAsync(new MemoryStream(photo.Main), category, AttachmentRules.MaxFileSize, cancellationToken);
                stored.Add(main.StorageKey);
                var small = await files.SaveAsync(new MemoryStream(photo.Thumbnail), category, AttachmentRules.MaxFileSize, cancellationToken);
                stored.Add(small.StorageKey);
                attachments.Add(new StoredAttachment(upload.FileName, "image/avif", main.Size, main.StorageKey, small.StorageKey, photo.Width, photo.Height));
                continue;
            }

            var blob = await files.SaveAsync(upload.Content, category, AttachmentRules.MaxFileSize, cancellationToken);
            stored.Add(blob.StorageKey);
            attachments.Add(new StoredAttachment(upload.FileName, type, blob.Size, blob.StorageKey, null, null, null));
        }

        return Result<IReadOnlyList<StoredAttachment>>.Success(attachments);
    }

    /// <summary>
    /// Deletes the files of a message that was not saved, unless a row names them after all: when the answer to a commit is lost,
    /// the save made again meets its own rows and looks like a failure (review R5-F02). When the check itself fails the files
    /// stay, for the sweep of the files nobody names: a stray file is unreachable, a message without its file is broken.
    /// </summary>
    /// <param name="named">Tells which files the rows name.</param>
    /// <param name="db">The database of the rows.</param>
    /// <param name="keys">The storage keys.</param>
    /// <returns>A task that completes when the files are dealt with.</returns>
    public async Task DeleteUnnamedAsync(IStoredFileReferences named, DbContext db, IReadOnlyCollection<string> keys)
    {
        ArgumentNullException.ThrowIfNull(named);
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0)
        {
            return;
        }

        IReadOnlySet<string> used;
        try
        {
            used = await named.FindAsync(db, [.. keys], CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return;
        }

        await DeleteAsync(keys.Where(key => !used.Contains(key)), CancellationToken.None);
    }

    /// <summary>
    /// Deletes stored files; a file that cannot be deleted stays (it is unreachable without its row).
    /// </summary>
    /// <param name="keys">The storage keys.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when deleted.</returns>
    public async Task DeleteAsync(IEnumerable<string> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keys);
        foreach (var key in keys)
        {
            try
            {
                await files.DeleteAsync(key, CancellationToken.None);
            }
            catch (IOException)
            {
                // Locked by a download in progress; harmless.
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
    }
}
