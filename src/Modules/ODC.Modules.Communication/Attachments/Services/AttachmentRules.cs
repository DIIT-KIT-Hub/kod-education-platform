using System.Collections.Frozen;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Communication.Attachments.Services;

/// <summary>
/// Size and type limits of the files of a message: of a chat or of a request to the support.
/// </summary>
internal static class AttachmentRules
{
    /// <summary>
    /// Maximum size of one file (25 MB).
    /// </summary>
    public const long MaxFileSize = 25L * 1024 * 1024;

    /// <summary>
    /// Maximum size of all files of one message (50 MB).
    /// </summary>
    public const long MaxMessageSize = 50L * 1024 * 1024;

    /// <summary>
    /// The largest request with a message and its files.
    /// </summary>
    public const long MaxRequestSize = MaxMessageSize + UploadRequestLimits.FormWithText;

    /// <summary>
    /// Gets the file types a message accepts (an allow-list: no executables, scripts, HTML or SVG), mapped to the MIME type
    /// they are downloaded with. Every file is downloaded as an attachment, never opened in the page.
    /// </summary>
    public static FrozenDictionary<string, string> FileTypes { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".doc"] = "application/msword",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xls"] = "application/vnd.ms-excel",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".ppt"] = "application/vnd.ms-powerpoint",
        [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        [".odt"] = "application/vnd.oasis.opendocument.text",
        [".ods"] = "application/vnd.oasis.opendocument.spreadsheet",
        [".odp"] = "application/vnd.oasis.opendocument.presentation",
        [".rtf"] = "application/rtf",
        [".txt"] = "text/plain",
        [".csv"] = "text/csv",
        [".md"] = "text/markdown",
        [".xml"] = "application/xml",
        [".json"] = "application/json",
        [".p7s"] = "application/pkcs7-signature",
        [".asics"] = "application/vnd.etsi.asic-s+zip",
        [".asice"] = "application/vnd.etsi.asic-e+zip",
        [".zip"] = "application/zip",
        [".7z"] = "application/x-7z-compressed",
        [".rar"] = "application/vnd.rar",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".avif"] = "image/avif",
        [".gif"] = "image/gif",
        [".heic"] = "image/heic",
        [".mp3"] = "audio/mpeg",
        [".m4a"] = "audio/mp4",
        [".wav"] = "audio/wav",
        [".mp4"] = "video/mp4",
        [".mov"] = "video/quicktime",
        [".webm"] = "video/webm",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the photo types shown in the conversation (optimized to AVIF); other images are sent as files.
    /// </summary>
    public static FrozenSet<string> PhotoExtensions { get; } = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, ".jpg", ".jpeg", ".png", ".webp", ".avif");

    /// <summary>
    /// Resolves the MIME type of a file by its extension.
    /// </summary>
    /// <param name="fileName">The file name.</param>
    /// <returns>The MIME type, or <see langword="null"/> when the type is not allowed in messages.</returns>
    public static string? ResolveFileType(string fileName)
        => FileTypes.TryGetValue(Path.GetExtension(fileName), out var type) ? type : null;
}
