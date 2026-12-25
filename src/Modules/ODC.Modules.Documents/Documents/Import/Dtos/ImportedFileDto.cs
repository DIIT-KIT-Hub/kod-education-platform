using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Import.Dtos;

/// <summary>
/// What an import says of one signed file: what is in it and, once it is imported, the document it became; or why it is
/// refused.
/// </summary>
/// <param name="File">The place of the signed file among those sent, from 0.</param>
/// <param name="FileName">Its name.</param>
/// <param name="Original">The place of the original it was checked against, if one was sent.</param>
/// <param name="ErrorCode">The code of the refusal, or <see langword="null"/>.</param>
/// <param name="Error">The refusal in words.</param>
/// <param name="Format">The format of the signatures.</param>
/// <param name="Contents">The documents in it: the first is the document, the others its annexes.</param>
/// <param name="Signatures">The signatures.</param>
/// <param name="DocumentId">The document it became; none for a trial.</param>
/// <param name="RegistrationNumber">The number of that document.</param>
public sealed record ImportedFileDto(
    int File,
    string FileName,
    int? Original,
    string? ErrorCode,
    string? Error,
    SignatureFormat? Format,
    IReadOnlyList<ImportedContentDto> Contents,
    IReadOnlyList<ImportedSignatureDto> Signatures,
    Guid? DocumentId,
    string? RegistrationNumber);
