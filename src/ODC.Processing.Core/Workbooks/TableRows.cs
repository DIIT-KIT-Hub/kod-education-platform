namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// The rows of a table as texts, from the first one in use to the last; an empty cell is an empty text.
/// </summary>
/// <param name="FirstRow">The number of the first of them in the file, so that a mistake is named by the row the person sees.</param>
/// <param name="Rows">The rows.</param>
public sealed record TableRows(int FirstRow, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    /// <summary>
    /// A table without rows.
    /// </summary>
    public static readonly TableRows None = new(1, []);
}
