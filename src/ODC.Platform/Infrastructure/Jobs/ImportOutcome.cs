namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// What an import did, or would do.
/// </summary>
/// <param name="Rows">How many rows the file has.</param>
/// <param name="Created">How many records are new.</param>
/// <param name="Updated">How many are changed.</param>
/// <param name="Unchanged">How many are the same already.</param>
/// <param name="Applied">Whether it is saved.</param>
/// <param name="Problems">What is wrong with the rows; with any of them nothing is saved.</param>
/// <param name="Notes">What else the import did or left to the person who ordered it, a sentence each in their language: whom it
/// wrote to, for one. They name nobody.</param>
public sealed record ImportOutcome(int Rows, int Created, int Updated, int Unchanged, bool Applied, IReadOnlyList<ImportProblem> Problems, IReadOnlyList<string>? Notes = null);
