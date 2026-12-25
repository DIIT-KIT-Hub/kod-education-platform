namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// A signature of a resolution by its author.
/// </summary>
/// <param name="Id">The signature.</param>
/// <param name="SignedAt">When it was received and verified.</param>
/// <param name="IsCurrent">Whether it covers the resolution as it is now; else the resolution was changed after it.</param>
public sealed record ResolutionSignatureDto(Guid Id, DateTimeOffset SignedAt, bool IsCurrent);
