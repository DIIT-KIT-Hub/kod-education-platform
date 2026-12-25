using ODC.Modules.Documents.Documents.Dtos;

namespace ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;

/// <summary>
/// An annex as the signature sheet and the verification protocol of its main document list it.
/// </summary>
/// <param name="Id">The annex.</param>
/// <param name="RegistrationNumber">Its registration number.</param>
/// <param name="Title">Its title.</param>
/// <param name="File">Its file with the SHA-256.</param>
/// <param name="SignatureCount">How many signatures under it count.</param>
/// <param name="VerificationAddress">The public address that verifies it, or <see langword="null"/> without a code in force.</param>
public sealed record VerificationAnnexDto(Guid Id, string? RegistrationNumber, string Title, DocumentFileInfoDto File, int SignatureCount, string? VerificationAddress);
