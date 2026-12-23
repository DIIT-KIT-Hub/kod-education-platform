using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.People.PermissionCatalog.Queries.ListPermissions;

/// <summary>
/// <c>GET /api/v1/permissions</c>.
/// </summary>
internal sealed class ListPermissionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, Handle);

    /// <summary>
    /// Lists every permission with its module and description.
    /// </summary>
    /// <returns>The permissions.</returns>
    private static Ok<List<PermissionDto>> Handle() => TypedResults.Ok(Permissions.All.Select(PermissionDto.From).ToList());
}
