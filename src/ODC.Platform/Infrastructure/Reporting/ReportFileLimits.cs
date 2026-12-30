namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// How a long list is divided so that its file opens: a sheet of Excel has 1 048 576 rows at most, so a workbook gets more
/// sheets; a workbook of too many sheets and a PDF of tens of thousands of pages open badly, so such a list is several files
/// in one archive. A CSV has no such limit and is always one file.
/// </summary>
/// <param name="SheetRows">The most rows of a sheet without its heading.</param>
/// <param name="BookSheets">The most sheets of a workbook.</param>
/// <param name="PdfRows">The most rows of a PDF.</param>
internal sealed record ReportFileLimits(int SheetRows = 1_048_575, int BookSheets = 3, int PdfRows = 50_000)
{
    /// <summary>
    /// The most rows of one file.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>The number of rows.</returns>
    public int RowsOf(ReportFormat format) => format switch
    {
        ReportFormat.Xlsx => SheetRows * BookSheets,
        ReportFormat.Pdf => PdfRows,
        _ => int.MaxValue,
    };
}
