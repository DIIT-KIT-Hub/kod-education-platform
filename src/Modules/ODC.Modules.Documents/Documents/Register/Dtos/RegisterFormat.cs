namespace ODC.Modules.Documents.Documents.Register.Dtos;

/// <summary>
/// The file format of an export of the document register.
/// </summary>
public enum RegisterFormat
{
    /// <summary>An Excel workbook.</summary>
    Xlsx = 0,

    /// <summary>A text file with separated values.</summary>
    Csv = 1,
}
