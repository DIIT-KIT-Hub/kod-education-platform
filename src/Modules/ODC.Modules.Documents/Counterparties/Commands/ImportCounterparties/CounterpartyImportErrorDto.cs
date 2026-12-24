namespace ODC.Modules.Documents.Counterparties.Commands.ImportCounterparties;

/// <summary>
/// A row of an imported file that cannot be taken.
/// </summary>
/// <param name="Row">The number of the row.</param>
/// <param name="Name">The name of the counterparty in it.</param>
/// <param name="Message">What is wrong.</param>
public sealed record CounterpartyImportErrorDto(int Row, string? Name, string Message);
