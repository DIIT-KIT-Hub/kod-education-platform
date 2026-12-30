namespace ODC.Modules.Documents.Counterparties.Commands.ImportCounterparties;

/// <summary>
/// What an import of counterparties does, or would do.
/// </summary>
/// <param name="TotalRows">How many rows the file has.</param>
/// <param name="ToCreate">How many counterparties are new.</param>
/// <param name="ToUpdate">How many are in the directory already and are updated.</param>
/// <param name="Unchanged">How many are in the directory just as the file has them.</param>
/// <param name="Applied">Whether the import was carried out (never after a trial run or with an error).</param>
/// <param name="Errors">The rows that cannot be taken.</param>
public sealed record CounterpartyImportReportDto(int TotalRows, int ToCreate, int ToUpdate, int Unchanged, bool Applied, IReadOnlyList<CounterpartyImportErrorDto> Errors);
