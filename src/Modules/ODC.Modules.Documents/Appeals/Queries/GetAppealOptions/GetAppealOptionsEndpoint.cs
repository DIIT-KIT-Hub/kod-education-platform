using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppealOptions;

/// <summary>
/// <c>GET /api/v1/appeals/options</c>.
/// </summary>
internal sealed class GetAppealOptionsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("options", HandleAsync);

    /// <summary>
    /// Reads the units, the topics and what the user may do.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>200 with the answer.</returns>
    private static async Task<Results<Ok<AppealOptionsDto>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<GetAppealOptionsQuery, Result<AppealOptionsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetAppealOptionsQuery(), cancellationToken)).ToOk();
}
