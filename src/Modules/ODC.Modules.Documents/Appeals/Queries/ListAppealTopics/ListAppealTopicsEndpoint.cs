using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.ListAppealTopics;

/// <summary>
/// <c>GET /api/v1/appeal-topics</c>.
/// </summary>
internal sealed class ListAppealTopicsEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet(string.Empty, HandleAsync);

    /// <summary>
    /// Lists the topics.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>200 with the answer.</returns>
    private static async Task<Results<Ok<IReadOnlyList<AppealTopicDto>>, ProblemHttpResult>> HandleAsync(
        IRequestHandler<ListAppealTopicsQuery, Result<IReadOnlyList<AppealTopicDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListAppealTopicsQuery(), cancellationToken)).ToOk();
}
