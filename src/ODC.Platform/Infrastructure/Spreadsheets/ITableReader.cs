using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Spreadsheets;

/// <summary>
/// Reads an uploaded table as texts: a workbook or a CSV file of a stranger, of which nothing is evaluated. With a
/// processing service (<c>Processing:Url</c>) it is opened there and never in this process.
/// </summary>
public interface ITableReader
{
    /// <summary>
    /// Reads a table.
    /// </summary>
    /// <param name="content">The file, at its start and seekable; it stays the caller's.</param>
    /// <param name="length">Its length.</param>
    /// <param name="format">How it is written.</param>
    /// <param name="maxRows">The most rows (the header included).</param>
    /// <param name="maxColumns">The most columns.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The rows (none for an empty table), or why there are none: a refusal of the file (400), or a reader that is busy or
    /// does not answer (503), when the same file may be read later.
    /// </returns>
    Task<Result<UploadedTable>> ReadAsync(Stream content, long length, TableFormat format, int maxRows, int maxColumns, CancellationToken cancellationToken);
}
