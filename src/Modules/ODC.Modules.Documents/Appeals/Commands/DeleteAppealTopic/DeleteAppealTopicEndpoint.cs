using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.DeleteAppealTopic;

/// <summary>
/// <c>DELETE /api/v1/appeal-topics/{id}</c>.
/// </summary>
internal sealed class DeleteAppealTopicEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Deletes a topic (409 <c>appeal_topic_in_use</c>).
    /// </summary>
    /// <param name="id">The topic.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DeleteAppealTopicCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteAppealTopicCommand(id), cancellationToken)).ToNoContent();
}
