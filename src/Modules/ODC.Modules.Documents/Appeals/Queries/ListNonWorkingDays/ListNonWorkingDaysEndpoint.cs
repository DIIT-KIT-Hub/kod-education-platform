using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.ListNonWorkingDays;

/// <summary>
/// <c>GET /api/v1/non-working-days</c>.
/// </summary>
internal sealed class ListNonWorkingDaysEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the days of the calendar, the latest first.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>200 with the answer.</returns>
    private static async Task<Results<Ok<IReadOnlyList<NonWorkingDayDto>>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<ListNonWorkingDaysQuery, Result<IReadOnlyList<NonWorkingDayDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListNonWorkingDaysQuery(), cancellationToken)).ToOk();
}
