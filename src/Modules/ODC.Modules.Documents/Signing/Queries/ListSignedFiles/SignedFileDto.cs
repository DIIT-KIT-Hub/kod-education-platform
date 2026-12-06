using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Signing.Queries.ListSignedFiles;

/// <summary>
/// A file signed with the file signing tool.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Title">The names of the signed files.</param>
/// <param name="FileCount">How many files the signature covers.</param>
/// <param name="Format">The signature format.</param>
/// <param name="Packaging">The packaging.</param>
/// <param name="Level">The signature level, or <see langword="null"/>.</param>
/// <param name="SignatureFileName">The name of the signature file.</param>
/// <param name="TotalSize">The bytes it takes.</param>
/// <param name="CreatedAt">When it was saved.</param>
/// <param name="SignedAt">The signing time the server read from the signature, or <see langword="null"/>.</param>
/// <param name="Check">Who verified the signature on the server, or <see langword="null"/> when it was not verified.</param>
/// <param name="Unverified">The code of the reason it was not verified, or <see langword="null"/>.</param>
/// <param name="SignerName">The signer's name from the certificate the server read, or <see langword="null"/>.</param>
/// <param name="IssuerName">The certificate's issuer, or <see langword="null"/>.</param>
/// <param name="Originals">The signed files kept beside a detached signature.</param>
public sealed record SignedFileDto(
    Guid Id,
    string Title,
    int FileCount,
    SignatureFormat Format,
    SignaturePackaging Packaging,
    string? Level,
    string SignatureFileName,
    long TotalSize,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SignedAt,
    SignatureCheck? Check,
    string? Unverified,
    string? SignerName,
    string? IssuerName,
    IReadOnlyList<SignedFileOriginalDto> Originals);
