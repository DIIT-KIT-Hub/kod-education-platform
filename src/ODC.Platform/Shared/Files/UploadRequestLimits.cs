namespace ODC.Platform.Shared.Files;

/// <summary>
/// The largest requests the uploading actions take (<c>[RequestSizeLimit]</c>): the files a request may hold
/// (<see cref="FileRules"/>) and the rest of its form — the other fields, the part headers and the boundaries.
/// </summary>
public static class UploadRequestLimits
{
    /// <summary>
    /// The file of a document with its details.
    /// </summary>
    public const long Document = FileRules.MaxDocumentSize + FormWithText;

    /// <summary>
    /// A signature file with what the signer says about it.
    /// </summary>
    public const long Signature = FileRules.MaxSignatureSize + FormWithText;

    /// <summary>
    /// A message with its files: of a chat or of a request.
    /// </summary>
    public const long Message = FileRules.MaxChatMessageSize + FormWithText;

    /// <summary>
    /// One photo: of a profile, of the news.
    /// </summary>
    public const long Image = FileRules.MaxImageSize + FormOfFile;

    /// <summary>
    /// The spreadsheet of an import.
    /// </summary>
    public const long Import = FileRules.MaxImportSize + FormOfFile;

    /// <summary>
    /// The rest of a form with texts a person writes (1 MB).
    /// </summary>
    private const long FormWithText = 1024 * 1024;

    /// <summary>
    /// The rest of a form with little more than its file (64 KB).
    /// </summary>
    private const long FormOfFile = 64 * 1024;
}
