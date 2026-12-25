namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// The stored evidence of a document's signatures. No taxpayer number and no address of a public check, whose code is a secret of the printed copy.
/// </summary>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="FileSha256">The SHA-256 of the file.</param>
/// <param name="FileSize">The size of the file in bytes.</param>
/// <param name="MainDocumentNumber">The number of the main document of an annex.</param>
/// <param name="Signatures">The signatures in force.</param>
/// <param name="AnnulledSignatures">Those that no longer count.</param>
public sealed record DocumentProtocolDto(
    string? RegistrationNumber,
    string Title,
    string FileSha256,
    long FileSize,
    string? MainDocumentNumber,
    IReadOnlyList<DocumentProtocolSignatureDto> Signatures,
    IReadOnlyList<DocumentProtocolSignatureDto> AnnulledSignatures);
