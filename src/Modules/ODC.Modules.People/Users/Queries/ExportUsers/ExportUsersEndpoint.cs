using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.ExportUsers;

/// <summary>
/// <c>GET</c> and <c>POST /api/v1/user-exports</c>.
/// </summary>
internal sealed class ExportUsersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var exports = api.MapGroup("user-exports").RequirePermission(Permissions.Users.Export).WithTags("UserExports");
        exports.MapGet(string.Empty, HandleAsync);
        exports.MapPost(string.Empty, SearchAsync);
    }

    /// <summary>
    /// Exports users matching the filters (one row per position; the format is compatible with imports).
    /// </summary>
    /// <param name="filter">The grid filters.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="format">The file format.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        [AsParameters] UserFilterDto filter,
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
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> SearchAsync(
        UserExportRequestDto export,
        IRequestHandler<ExportUsersQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ExportUsersQuery(export.ToFilter(), export.Format!.Value, export.TaxNumber ?? string.Empty), cancellationToken)).ToFile();
}
