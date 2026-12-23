using ODC.Modules.People.Users.Commands.ImportUsers;
using ODC.Modules.People.Users.Queries.GetUserImportTemplate;
using ODC.Modules.People.Users.Queries.ListImportRoles;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.People.Users.Endpoints;

/// <summary>
/// The import of people from a spreadsheet.
/// </summary>
internal static class UserImportsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/user-imports</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapUserImports(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/user-imports")
            .WithTags("UserImports")
            .RequirePermission(Permissions.Users.Import)
            .MapEndpoint<ImportUsersEndpoint>()
            .MapEndpoint<ListImportRolesEndpoint>()
            .MapEndpoint<GetUserImportTemplateEndpoint>();
}
