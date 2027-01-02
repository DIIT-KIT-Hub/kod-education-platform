using ODC.Modules.Documents.Documents.Import.Domain;

namespace ODC.Modules.Documents.Documents.Import.Dtos;

/// <summary>
/// The two reports of a check by the trusted lists of the EU.
/// </summary>
/// <param name="MadeAt">When the file was checked.</param>
/// <param name="ListsAt">When the trusted lists used were fetched.</param>
/// <param name="EtsiSize">The size of the validation report by ETSI TS 119 102-2 (XML), in bytes.</param>
/// <param name="PdfSize">The size of the PDF report, in bytes.</param>
public sealed record EuropeanReportsDto(DateTimeOffset MadeAt, DateTimeOffset ListsAt, long EtsiSize, long PdfSize)
{
    /// <summary>
    /// Describes the kept reports.
    /// </summary>
    /// <param name="reports">Both, or none.</param>
    /// <returns>The reports, or <see langword="null"/>.</returns>
    internal static EuropeanReportsDto? Of(IReadOnlyCollection<EuropeanReport> reports)
    {
        var etsi = reports.FirstOrDefault(static r => r.Kind == EuropeanReportKind.Etsi);
        var pdf = reports.FirstOrDefault(static r => r.Kind == EuropeanReportKind.Pdf);
        return etsi is null || pdf is null ? null : new EuropeanReportsDto(etsi.MadeAt, etsi.ListsAt, etsi.File.Size, pdf.File.Size);
    }
}
