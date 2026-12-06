using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Home.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Home.Queries.GetDashboard;

/// <summary>
/// <c>GET /api/v1/dashboard</c>.
/// </summary>
internal sealed class GetDashboardEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapGet("dashboard", HandleAsync).WithTags("Dashboard");

    /// <summary>
    /// Gets the key figures, the documents waiting for the user's signature and the latest news (sections the user has
    /// no access to are empty).
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The summary.</returns>
    private static async Task<Ok<DashboardSummaryDto>> HandleAsync(IRequestHandler<GetDashboardQuery, DashboardSummaryDto> handler, CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new GetDashboardQuery(), cancellationToken));
}
