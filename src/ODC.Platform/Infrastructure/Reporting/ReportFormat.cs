namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// The formats of a file the cabinet makes.
/// </summary>
public enum ReportFormat
{
    /// <summary>
    /// A workbook of Excel in the house style.
    /// </summary>
    Xlsx,

    /// <summary>
    /// Values separated by semicolons (UTF-8 with a byte order mark): data for other programs, so it has no style.
    /// </summary>
    Csv,

    /// <summary>
    /// A PDF in the house style, ready to be printed.
    /// </summary>
    Pdf,
}
