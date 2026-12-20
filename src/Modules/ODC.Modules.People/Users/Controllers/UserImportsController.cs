using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Roles.Queries.ListRoleOptions;
using ODC.Modules.People.Users.Commands.ImportUsers;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Queries.GetUserImportTemplate;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Controllers;

/// <summary>
/// The import of people from a spreadsheet.
/// </summary>
[Route("api/v1/user-imports")]
[RequirePermission(Permissions.Users.Import)]
internal sealed class UserImportsController : ApiControllerBase
{
    /// <summary>
    /// The rate limit of the import: one person imports (or tries a file) at most <see cref="RateLimitOptions.UserImports"/>
    /// times an hour (review R2-Q01).
    /// </summary>
    public const string RateLimitPolicy = "user-imports";

    /// <summary>
    /// Imports users. Nothing is saved when any row is invalid.
    /// </summary>
    /// <param name="file">The XLSX or CSV file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="dryRun">Whether the file is only validated.</param>
    /// <returns>201 with the report when applied, 200 with the report otherwise.</returns>
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicy)]
    [RequestSizeLimit(FileRules.MaxImportSize + (64 * 1024))]
    public async Task<Results<Created<UserImportReportDto>, Ok<UserImportReportDto>, ProblemHttpResult>> ImportUsersAsync(
        IFormFile file,
        IRequestHandler<ImportUsersCommand, Result<UserImportReportDto>> handler,
        CancellationToken cancellationToken,
        bool dryRun = false)
    {
        await using var content = file.OpenReadStream();
        var result = await handler.HandleAsync(new ImportUsersCommand(new FileUpload(content, file.FileName, file.ContentType, file.Length), dryRun), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        return result.Value.Applied ? TypedResults.Created((string?)null, result.Value) : TypedResults.Ok(result.Value);
    }

    /// <summary>
    /// Lists the role codes the import file may use.
    /// </summary>
    /// <param name="roles">Lists the roles.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The roles.</returns>
    [HttpGet("roles")]
    public async Task<Ok<IReadOnlyList<RoleOptionDto>>> ListImportRolesAsync(
        IRequestHandler<ListRoleOptionsQuery, IReadOnlyList<RoleOptionDto>> roles,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await roles.HandleAsync(new ListRoleOptionsQuery(), cancellationToken));

    /// <summary>
    /// Downloads the import template with sample rows.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="format">The file format.</param>
    /// <returns>The file.</returns>
    [HttpGet("template")]
    public async Task<Results<FileStreamHttpResult, ProblemHttpResult>> GetUserImportTemplateAsync(
        IRequestHandler<GetUserImportTemplateQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken,
        SpreadsheetFormat format = SpreadsheetFormat.Xlsx)
        => (await handler.HandleAsync(new GetUserImportTemplateQuery(format), cancellationToken)).ToFile();
}
