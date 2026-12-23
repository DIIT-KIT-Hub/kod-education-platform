using System.Collections.Frozen;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Size and type limits of the files of documents and their signatures.
/// </summary>
internal static class DocumentFileRules
{
    /// <summary>
    /// Maximum size of a document file (25 MB): the browser signing library keeps the whole file in its fixed-size heap.
    /// </summary>
    public const long MaxDocumentSize = 25L * 1024 * 1024;

    /// <summary>
    /// Maximum size of a signature file; enveloped formats contain the document itself (40 MB).
    /// </summary>
    public const long MaxSignatureSize = 40L * 1024 * 1024;

    /// <summary>
    /// The largest request with the file of a document and its details.
    /// </summary>
    public const long MaxDocumentRequestSize = MaxDocumentSize + UploadRequestLimits.FormWithText;

    /// <summary>
    /// The largest request with a signature file and what the signer says about it.
    /// </summary>
    public const long MaxSignatureRequestSize = MaxSignatureSize + UploadRequestLimits.FormWithText;

    /// <summary>
    /// Gets the allowed document extensions mapped to their canonical MIME types.
    /// </summary>
    public static FrozenDictionary<string, string> DocumentTypes { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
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
        [".rtf"] = "application/rtf",
        [".txt"] = "text/plain",
        [".xml"] = "application/xml",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".zip"] = "application/zip",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Resolves the canonical MIME type of a document by its extension.
    /// </summary>
    /// <param name="fileName">The file name.</param>
    /// <returns>The MIME type, or <see langword="null"/> when the extension is not allowed.</returns>
    public static string? ResolveDocumentType(string fileName)
        => DocumentTypes.TryGetValue(Path.GetExtension(fileName), out var type) ? type : null;
}
