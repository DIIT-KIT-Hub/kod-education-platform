namespace ODC.Modules.Documents.Documents.Import.Dtos;

/// <summary>
/// The outcome of an import, a line for every signed file.
/// </summary>
/// <param name="IsCommitted">Whether the documents were created; a trial stores nothing.</param>
/// <param name="Accepted">How many files are accepted.</param>
/// <param name="Refused">How many are refused.</param>
/// <param name="Files">The files in the order they were sent.</param>
public sealed record ImportReportDto(bool IsCommitted, int Accepted, int Refused, IReadOnlyList<ImportedFileDto> Files);
