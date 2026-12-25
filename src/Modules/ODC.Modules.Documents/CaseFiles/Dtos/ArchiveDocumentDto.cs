namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// A document in the inventory of the archive package.
/// </summary>
/// <param name="Position">Its place in the case.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="RegisteredOn">The Kyiv day of registration.</param>
/// <param name="Title">The title.</param>
/// <param name="TypeName">The type.</param>
/// <param name="MainDocumentNumber">The document it is an annex of, if it is one.</param>
/// <param name="File">The path of its file inside the package.</param>
/// <param name="Sha256">The digest of the file.</param>
/// <param name="Signatures">Its signatures.</param>
internal sealed record ArchiveDocumentDto(
    int Position,
    string? RegistrationNumber,
    DateOnly RegisteredOn,
    string Title,
    string TypeName,
    string? MainDocumentNumber,
    string File,
    string Sha256,
    IReadOnlyList<ArchiveSignatureDto> Signatures);
