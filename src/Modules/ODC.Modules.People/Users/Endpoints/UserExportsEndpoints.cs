using ODC.Modules.People.Users.Queries.ExportUsers;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.People.Users.Endpoints;

/// <summary>
/// The export of people to a spreadsheet.
/// </summary>
internal static class UserExportsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/user-exports</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapUserExports(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/user-exports")
            .WithTags("UserExports")
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .RequirePermission(Permissions.Users.Export)
            .MapEndpoint<ExportUsersEndpoint>()
            .MapEndpoint<ExportUserSearchEndpoint>();
}
