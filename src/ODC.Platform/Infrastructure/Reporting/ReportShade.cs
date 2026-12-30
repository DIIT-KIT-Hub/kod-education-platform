using System.Globalization;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A shade of grey from black (0) to white (255): the cabinet prints in no other colour.
/// </summary>
/// <param name="Level">How light it is.</param>
internal readonly record struct ReportShade(byte Level)
{
    /// <summary>
    /// Gets the shade as a PDF names it: from 0 to 1.
    /// </summary>
    public string Grey => (Level / 255d).ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>
    /// Gets the shade as a workbook names it: eight hexadecimal digits, the first two of which say that it is opaque.
    /// </summary>
    public string Argb => string.Create(CultureInfo.InvariantCulture, $"FF{Level:X2}{Level:X2}{Level:X2}");
}
