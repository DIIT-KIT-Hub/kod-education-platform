using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Queries.ExportUsers;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Controllers;

/// <summary>
/// The export of people to a spreadsheet.
/// </summary>
[Route("api/v1/user-exports")]
[EnableRateLimiting(RateLimitPolicies.ExpensiveReads)]
[RequirePermission(Permissions.Users.Export)]
internal sealed class UserExportsController : ApiControllerBase
{
    /// <summary>
    /// Exports users matching the filters (one row per position; the format is compatible with imports).
    /// </summary>
    /// <param name="filter">The grid filters.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="format">The file format.</param>
    /// <returns>The file.</returns>
    [HttpGet]
    public async Task<Results<FileStreamHttpResult, ProblemHttpResult>> ExportUsersAsync(
        [FromQuery] UserFilterDto filter,
        IRequestHandler<ExportUsersQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken,
        SpreadsheetFormat format = SpreadsheetFormat.Xlsx)
        => (await handler.HandleAsync(new ExportUsersQuery(filter, format), cancellationToken)).ToFile();

    /// <summary>
    /// Exports the accounts holding a taxpayer number (platform administrators only). The number comes in the body, never
    /// in the address, which the proxy's log keeps.
    /// </summary>
    /// <param name="export">The number with the filters and the format.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    [HttpPost]
    public async Task<Results<FileStreamHttpResult, ProblemHttpResult>> ExportUserSearchAsync(
        UserExportRequestDto export,
        IRequestHandler<ExportUsersQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ExportUsersQuery(export.ToFilter(), export.Format!.Value, export.TaxNumber ?? string.Empty), cancellationToken)).ToFile();
}
