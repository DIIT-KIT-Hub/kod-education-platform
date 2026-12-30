namespace ODC.Platform.Infrastructure.Spreadsheets;

/// <summary>
/// How an uploaded table is written.
/// </summary>
public enum TableFormat
{
    /// <summary>
    /// A workbook of Excel (.xlsx), whose first sheet is read.
    /// </summary>
    Xlsx,

    /// <summary>
    /// A .csv file.
    /// </summary>
    Csv,
}
