namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// An entry of the archive package as its manifest names it.
/// </summary>
/// <param name="Name">The path inside the package.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Sha256">The digest.</param>
internal sealed record ArchiveEntryDto(string Name, long Size, string Sha256);
