namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// What became of an uploaded table, with its rows when it was read.
/// </summary>
/// <param name="Verdict">What became of it.</param>
/// <param name="Table">The rows (<see cref="TableVerdict.Read"/> only).</param>
/// <param name="Cell">The address of the cell (<see cref="TableVerdict.Formula"/> only).</param>
public sealed record TableOutcome(TableVerdict Verdict, TableRows? Table = null, string? Cell = null);
