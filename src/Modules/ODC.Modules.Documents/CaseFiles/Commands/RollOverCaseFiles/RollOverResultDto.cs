namespace ODC.Modules.Documents.CaseFiles.Commands.RollOverCaseFiles;

/// <summary>
/// What copying a nomenclature did.
/// </summary>
/// <param name="Year">The year it was copied to.</param>
/// <param name="Copied">How many cases were copied.</param>
/// <param name="Skipped">How many were left out: their index is taken in that year, or their unit is closed.</param>
public sealed record RollOverResultDto(int Year, int Copied, int Skipped);
