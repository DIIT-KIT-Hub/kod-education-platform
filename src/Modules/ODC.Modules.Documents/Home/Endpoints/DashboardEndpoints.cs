using ODC.Modules.Documents.Home.Queries.GetDashboard;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Documents.Home.Endpoints;

/// <summary>
/// The home page.
/// </summary>
internal static class DashboardEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/dashboard</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDashboard(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/dashboard")
            .WithTags("Dashboard")
            .MapEndpoint<GetDashboardEndpoint>();
}
