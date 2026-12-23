namespace ODC.Platform.Shared.Files;

/// <summary>
/// Size limits of the uploads several modules take; the limits of one module's files are that module's.
/// </summary>
public static class FileRules
{
    /// <summary>
    /// Maximum size of an uploaded photo before optimization (15 MB): news images, covers and profile photos.
    /// </summary>
    public const long MaxImageSize = 15L * 1024 * 1024;
}
