namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// A signature of a document: who, when and in what format.
/// </summary>
/// <param name="Name">The signer's name.</param>
/// <param name="SignedAt">The time of the signature.</param>
/// <param name="Format">The format.</param>
/// <param name="Level">The level.</param>
public sealed record DocumentCardSignatureDto(
    string Name,
    DateTimeOffset SignedAt,
    string Format,
    string? Level);
