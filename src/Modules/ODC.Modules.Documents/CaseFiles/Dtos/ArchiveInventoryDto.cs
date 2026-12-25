namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// The inventory of the archive package (<c>inventory.json</c>).
/// </summary>
/// <param name="CaseFile">The case.</param>
/// <param name="Documents">Its documents.</param>
internal sealed record ArchiveInventoryDto(ArchiveCaseDto CaseFile, IReadOnlyList<ArchiveDocumentDto> Documents);
