using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Roles.Queries.ListRoleOptions;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.ImportUsers;

/// <summary>
/// <c>POST /api/v1/user-imports</c> (multipart) and <c>GET /api/v1/user-imports/roles</c>. One person imports (or
/// tries a file) at most <see cref="RateLimitOptions.UserImports"/> times an hour (rate limit
/// <see cref="RateLimitPolicy"/>, review R2-Q01).
/// </summary>
internal sealed class ImportUsersEndpoint : IEndpoint
{
    /// <summary>
    /// The rate limit policy: imports and trial runs per person in an hour.
    /// </summary>
    public const string RateLimitPolicy = "user-imports";

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var imports = UserDirectory.MapUserImports(api);
        imports.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(RateLimitPolicy)
            .WithMetadata(new RequestSizeLimitAttribute(FileRules.MaxImportSize + (64 * 1024)));
        imports.MapGet("roles", GetRolesAsync);
    }

    /// <summary>
    /// The partition of the rate limit <see cref="RateLimitPolicy"/> a request falls into: its person (or, signed out,
    /// its client address) with at most <paramref name="limit"/> imports in an hour.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="limit">The imports one person may send in an hour.</param>
    /// <returns>The partition.</returns>
    internal static RateLimitPartition<string> Partition(HttpContext context, int limit)
        => RateLimitPartition.GetFixedWindowLimiter(
            $"user-imports:{context.User.UserId?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)}",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromHours(1) });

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

    /// <summary>
    /// Lists the role codes the import file may use.
    /// </summary>
    /// <param name="roles">Lists the roles.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The roles.</returns>
    private static async Task<Ok<IReadOnlyList<RoleOptionDto>>> GetRolesAsync(IRequestHandler<ListRoleOptionsQuery, IReadOnlyList<RoleOptionDto>> roles, CancellationToken cancellationToken)
        => TypedResults.Ok(await roles.HandleAsync(new ListRoleOptionsQuery(), cancellationToken));
}
