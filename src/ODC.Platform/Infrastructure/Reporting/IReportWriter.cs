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
    /// Makes an empty list of rows, which goes to the disk as it grows long; whoever made it disposes of it once the file is
    /// written.
    /// </summary>
    /// <returns>The rows.</returns>
    ReportRows NewRows();

    /// <summary>
    /// Writes a list of any length. One too long for a file that opens well is several files in one archive.
    /// </summary>
    /// <param name="table">The list.</param>
    /// <param name="format">The format.</param>
    /// <param name="name">The name of the file in Latin letters without a moment and an extension, which are added.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or a refusal: 503 <c>report_busy</c>.</returns>
    Task<Result<DownloadableFile>> WriteAsync(ReportTable table, ReportFormat format, string name, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a sheet as a PDF.
    /// </summary>
    /// <param name="paper">The sheet.</param>
    /// <param name="name">The name of the file in Latin letters without an extension.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or a refusal: 503 <c>report_busy</c>.</returns>
    Task<Result<DownloadableFile>> WriteAsync(ReportPaper paper, string name, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps an archive of an organization's own files while it is made, on the disk once it is large. The service adds
    /// nothing to them.
    /// </summary>
    /// <param name="fileName">The name of the archive with its extension.</param>
    /// <param name="write">Writes it from its beginning to its end, or says why there is none.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The archive, or the refusal.</returns>
    Task<Result<DownloadableFile>> PackAsync(string fileName, Func<Stream, CancellationToken, Task<Error?>> write, CancellationToken cancellationToken);
}
