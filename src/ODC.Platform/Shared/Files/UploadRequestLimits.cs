namespace ODC.Platform.Shared.Files;

/// <summary>
/// The largest requests the uploading endpoints take (<c>LimitRequestSize</c>): the files a request may hold and the rest of
/// its form — the other fields, the part headers and the boundaries. A module adds that rest to the size of its own files.
/// </summary>
public static class UploadRequestLimits
{
    /// <summary>
    /// The rest of a form with texts a person writes (1 MB).
    /// </summary>
    public const long FormWithText = 1024 * 1024;

    /// <summary>
    /// The rest of a form with little more than its file (64 KB).
    /// </summary>
    public const long FormOfFile = 64 * 1024;

    /// <summary>
    /// One photo: of a profile, of the news.
    /// </summary>
    public const long Image = FileRules.MaxImageSize + FormOfFile;
}
