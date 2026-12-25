using ODC.Modules.Documents.Documents.Search.Dtos;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// Public metadata of a document file. The SHA-256 digest lets the browser verify integrity before signing.
/// </summary>
/// <param name="FileName">The file name.</param>
/// <param name="ContentType">The MIME type.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Sha256">The lowercase hexadecimal SHA-256 digest.</param>
/// <param name="IsPdf">Whether the file is a PDF (PAdES is available).</param>
/// <param name="TextStatus">Whether the text of the file can be searched, where the card tells it (not to guests).</param>
/// <param name="IsTextTruncated">Whether only the beginning of a long text can be searched.</param>
public sealed record DocumentFileInfoDto(
    string FileName,
    string ContentType,
    long Size,
    string Sha256,
    bool IsPdf,
    DocumentTextStatus? TextStatus = null,
    bool IsTextTruncated = false);
