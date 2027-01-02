using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Import.Dtos;

/// <summary>
/// How a document signed elsewhere came into the cabinet, for its card.
/// </summary>
/// <param name="ImportedBy">Who brought it in.</param>
/// <param name="ImportedAt">When.</param>
/// <param name="CheckedAt">When its signatures were last checked.</param>
/// <param name="DocumentDate">The day the document itself bears, if it was told.</param>
/// <param name="FileName">The name of the received file.</param>
/// <param name="FileSize">Its size in bytes.</param>
/// <param name="FileSha256">Its SHA-256.</param>
/// <param name="Format">The format of the signatures.</param>
/// <param name="CanRecheck">Whether the reader may have the signatures checked again.</param>
/// <param name="Signatures">The signatures in the order of the file.</param>
/// <param name="EuropeanReports">The reports of the last check by the trusted lists of the EU, if one was made.</param>
public sealed record DocumentImportDto(
    UserRefDto ImportedBy,
    DateTimeOffset ImportedAt,
    DateTimeOffset CheckedAt,
    DateOnly? DocumentDate,
    string FileName,
    long FileSize,
    string FileSha256,
    SignatureFormat Format,
    bool CanRecheck,
    IReadOnlyList<ImportedSignatureDto> Signatures,
    EuropeanReportsDto? EuropeanReports);
