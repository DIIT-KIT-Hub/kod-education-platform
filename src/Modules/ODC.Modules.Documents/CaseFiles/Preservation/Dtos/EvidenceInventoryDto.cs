namespace ODC.Modules.Documents.CaseFiles.Preservation.Dtos;

/// <summary>
/// The list of the files an evidence record covers. The record covers the list too, so what the cabinet established about
/// each signature is proven to have existed with the files.
/// </summary>
/// <param name="Format">The name of the format.</param>
/// <param name="Year">The year of the case.</param>
/// <param name="Index">The index of the case.</param>
/// <param name="Files">The files, each stored one once.</param>
internal sealed record EvidenceInventoryDto(string Format, int Year, string Index, IReadOnlyList<EvidenceInventoryFileDto> Files);
