using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Documents.Home.Queries.GetDashboard;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;

namespace ODC.Modules.Documents.Home.Controllers;

/// <summary>
/// The home page.
/// </summary>
[Route("api/v1/dashboard")]
internal sealed class DashboardController : ApiControllerBase
{
    /// <summary>
    /// Gets the key figures, the documents waiting for the user's signature and the latest news (sections the user has
    /// no access to are empty).
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The summary.</returns>
    [HttpGet]
    public async Task<Ok<DashboardSummaryDto>> GetDashboardAsync(
        IRequestHandler<GetDashboardQuery, DashboardSummaryDto> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new GetDashboardQuery(), cancellationToken));
}
