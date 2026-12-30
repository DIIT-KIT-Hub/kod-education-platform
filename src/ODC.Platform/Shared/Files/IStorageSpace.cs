namespace ODC.Platform.Shared.Files;

/// <summary>
/// Whether the disk still has room for attachments: below the reserve (<c>Storage:AttachmentReserveMegabytes</c>) chats
/// and requests take no new files, so documents and signatures of every organization can still be saved.
/// </summary>
public interface IStorageSpace
{
    /// <summary>
    /// Whether attachments of a size leave the reserve untouched.
    /// </summary>
    /// <param name="size">The bytes about to be stored (none: whether the reserve is touched already).</param>
    /// <returns>Whether they do.</returns>
    bool HasRoomFor(long size);

    /// <summary>
    /// Whether the disk of this server has room for work of a size (a file on its way), wherever the files are kept.
    /// </summary>
    /// <param name="size">The bytes about to be written.</param>
    /// <returns>Whether it has.</returns>
    bool HasRoomToWork(long size) => HasRoomFor(size);
}
