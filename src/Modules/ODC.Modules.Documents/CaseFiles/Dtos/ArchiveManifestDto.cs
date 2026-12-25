namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// The manifest of the archive package (<c>manifest.json</c>).
/// </summary>
/// <param name="Format">The version of the layout.</param>
/// <param name="CreatedAt">When the package was made.</param>
/// <param name="CaseFile">The case.</param>
/// <param name="DocumentCount">How many documents it holds.</param>
/// <param name="Entries">Every other entry with its digest.</param>
internal sealed record ArchiveManifestDto(int Format, DateTimeOffset CreatedAt, ArchiveCaseDto CaseFile, int DocumentCount, IReadOnlyList<ArchiveEntryDto> Entries);
