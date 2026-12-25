using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.GetResolutionDueDay;

/// <summary>
/// <c>GET /api/v1/resolutions/due-day</c>.
/// </summary>
internal sealed class GetResolutionDueDayEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group) => group.MapGet("due-day", HandleAsync);

    /// <summary>
    /// Previews the last day so many working days from today give; today itself is not counted.
    /// </summary>
    /// <param name="workingDays">How many.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The day.</returns>
    private static async Task<Results<Ok<ResolutionDueDayDto>, ProblemHttpResult>> HandleAsync(
        int workingDays,
        IRequestHandler<GetResolutionDueDayQuery, Result<ResolutionDueDayDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetResolutionDueDayQuery(workingDays), cancellationToken)).ToOk();
}
