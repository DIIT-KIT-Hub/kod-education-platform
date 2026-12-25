namespace ODC.Modules.Documents.Documents.Seals.Dtos;

/// <summary>
/// The organization whose seal the signing window puts on a document.
/// </summary>
/// <param name="Name">Its name.</param>
/// <param name="Code">Its code (ЄДРПОУ), which the certificate of the seal must carry.</param>
public sealed record SealingOrganizationDto(string Name, string Code);
