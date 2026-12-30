namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// How a table is written.
/// </summary>
public enum TableKind
{
    /// <summary>
    /// A workbook of Excel, whose first sheet is read.
    /// </summary>
    Xlsx,

    /// <summary>
    /// Texts between separators.
    /// </summary>
    Csv,
}
