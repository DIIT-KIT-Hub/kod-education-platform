namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// What a kept file belongs to: each area has quotas of its own (<see cref="StorageQuotaOptions"/>). The files of the
/// signing tool have theirs apart (<c>Signing:SignedFiles</c>).
/// </summary>
public enum StorageArea
{
    /// <summary>
    /// The files and photos of chat messages.
    /// </summary>
    Chats = 1,

    /// <summary>
    /// The files of documents (the versions their authors uploaded).
    /// </summary>
    Documents = 2,

    /// <summary>
    /// The files and photos of requests to the platform support.
    /// </summary>
    Requests = 3,

    /// <summary>
    /// The files of an organization's imports and exports done in the background.
    /// </summary>
    Jobs = 4,
}
