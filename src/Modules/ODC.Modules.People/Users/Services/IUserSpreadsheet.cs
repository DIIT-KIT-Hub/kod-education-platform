using ODC.Modules.People.Users.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Services;

/// <summary>
/// Reads user spreadsheets.
/// </summary>
public interface IUserSpreadsheet
{
    /// <summary>
    /// Reads user rows. Columns are matched by header names (Ukrainian or English).
    /// </summary>
    /// <param name="content">The file, at its start and seekable.</param>
    /// <param name="length">Its length.</param>
    /// <param name="format">The file format.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows, or why the file is refused or cannot be read now.</returns>
    Task<Result<IReadOnlyList<UserSheetRow>>> ReadAsync(Stream content, long length, SpreadsheetFormat format, CancellationToken cancellationToken);
}
