namespace ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;

/// <summary>
/// What the public page tells of an annex of a verified document: enough to compare a file with the registered one and to
/// open the annex's own page, where its signatures are. Never its title nor the name of its file.
/// </summary>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="FileSha256">The SHA-256 of the registered file.</param>
/// <param name="FileSize">The size of the file in bytes.</param>
/// <param name="SignatureCount">How many signatures under it count.</param>
/// <param name="VerificationAddress">The public address of the annex, or <see langword="null"/> without a code in force.</param>
public sealed record VerifiedAnnexDto(string? RegistrationNumber, string FileSha256, long FileSize, int SignatureCount, string? VerificationAddress);
