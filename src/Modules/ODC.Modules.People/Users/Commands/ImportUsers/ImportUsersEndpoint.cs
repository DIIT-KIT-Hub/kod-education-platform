using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.ImportUsers;

/// <summary>
/// <c>POST /api/v1/user-imports</c>.
/// </summary>
internal sealed class ImportUsersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(UserRateLimitPolicies.UserImports)
            .LimitRequestSize(ImportUsersHandler.MaxRequestSize);

    /// <summary>
    /// Imports users. Nothing is saved when any row is invalid.
    /// </summary>
    /// <param name="file">The XLSX or CSV file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="dryRun">Whether the file is only validated.</param>
    /// <returns>201 with the report when applied, 200 with the report otherwise.</returns>
    private static async Task<Results<Created<UserImportReportDto>, Ok<UserImportReportDto>, ProblemHttpResult>> HandleAsync(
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
}
