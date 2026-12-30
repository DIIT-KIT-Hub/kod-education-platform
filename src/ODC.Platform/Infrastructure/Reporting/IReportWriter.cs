using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// The report service (ADR 0012): the only way the cabinet makes a file of its own — registers, journals, sheets, protocols,
/// templates of imports. Every such file has the house style, which no caller chooses or switches off. The files of
/// organizations (uploaded documents, their .docx templates, texts on their letterheads) never pass through it.
/// </summary>
public interface IReportWriter
{
    /// <summary>
    /// Writes a list.
    /// </summary>
    /// <param name="table">The list.</param>
    /// <param name="format">The format.</param>
    /// <param name="name">The name of the file in Latin letters without a moment and an extension, which are added.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or a refusal: 503 <c>report_busy</c>, 400 <c>export_too_large</c> for a PDF of too many rows.</returns>
    Task<Result<DownloadableFile>> WriteAsync(ReportTable table, ReportFormat format, string name, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a sheet as a PDF.
    /// </summary>
    /// <param name="paper">The sheet.</param>
    /// <param name="name">The name of the file in Latin letters without an extension.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or a refusal: 503 <c>report_busy</c>.</returns>
    Task<Result<DownloadableFile>> WriteAsync(ReportPaper paper, string name, CancellationToken cancellationToken);
}
