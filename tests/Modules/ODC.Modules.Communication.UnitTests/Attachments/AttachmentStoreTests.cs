using ODC.Modules.Communication.Attachments.Services;
using ODC.Modules.Communication.UnitTests.Support;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.UnitTests.Attachments;

/// <summary>
/// The photos of a chat or request message: handed to the image processor unread (review R4-C01), and refused when the
/// server cannot encode them again, never kept with the place and time they were taken (review R3-C05).
/// </summary>
public sealed class AttachmentStoreTests
{
    /// <summary>
    /// The private storage.
    /// </summary>
    private readonly TwoOrganizations.MemoryFileStorage _files = new();

    /// <summary>
    /// The keys of the files stored for the message.
    /// </summary>
    private readonly List<string> _stored = [];

    [Fact]
    public async Task A_photo_is_handed_over_as_it_came_and_only_its_renditions_are_stored()
    {
        var images = new RecordingImageProcessor(static () => new ProcessedImage([1, 2, 3], [4], 100, 80));
        var photo = Photo();

        var attachment = Assert.Single((await StoreAsync(images, photo)).Ok());

        Assert.Equal((photo.Content, 0L, photo.Length), Assert.Single(images.Received));
        Assert.Equal(("image/avif", 100, 80), (attachment.ContentType, attachment.Width, attachment.Height));
        byte[][] renditions = [[1, 2, 3], [4]];
        Assert.Equal(renditions, _stored.Select(key => _files.Stored[key]));
    }

    [Fact]
    public async Task A_photo_too_large_to_encode_is_refused_and_not_kept_as_it_came()
    {
        var result = await StoreAsync(new RecordingImageProcessor(static () => throw new ImageProcessingException("The image has too many pixels.")), Photo());

        Assert.Equal(("image_too_complex", ErrorType.Validation), (result.Error?.Code, result.Failure()));

        // A message takes ten files: the refusal names the one to shrink (review R3-D04).
        Assert.Contains("«фото.png»", result.Error!.Message, StringComparison.Ordinal);
        Assert.Empty(_files.Stored);
    }

    [Fact]
    public async Task A_photo_nobody_can_read_is_refused_by_its_name_and_not_kept_as_it_came()
    {
        var result = await StoreAsync(new RecordingImageProcessor(static () => null), Photo());

        Assert.Equal(("photo_unreadable", ErrorType.Validation), (result.Error?.Code, result.Failure()));
        Assert.Contains("«фото.png»", result.Error!.Message, StringComparison.Ordinal);
        Assert.Empty(_files.Stored);
    }

    /// <summary>
    /// A photo whose first bytes are those of a PNG.
    /// </summary>
    /// <returns>The upload.</returns>
    private static FileUpload Photo()
    {
        byte[] content = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2];
        return new FileUpload(new MemoryStream(content), "фото.png", "image/png", content.Length);
    }

    /// <summary>
    /// Stores the only file of a message.
    /// </summary>
    /// <param name="images">The image processor.</param>
    /// <param name="upload">The file.</param>
    /// <returns>The result.</returns>
    private Task<Result<IReadOnlyList<StoredAttachment>>> StoreAsync(RecordingImageProcessor images, FileUpload upload)
        => new AttachmentStore(images, _files, new TwoOrganizations.ScriptedStorageSpace(), ScriptedFileScanner.Off())
            .StoreAsync([upload], "chats", AuditTrail.Organization, 10, static extension => extension, _stored, TestContext.Current.CancellationToken);
}
