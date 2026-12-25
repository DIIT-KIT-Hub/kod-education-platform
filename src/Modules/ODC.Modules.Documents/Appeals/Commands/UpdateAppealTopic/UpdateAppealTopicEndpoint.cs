using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.UpdateAppealTopic;

/// <summary>
/// <c>PUT /api/v1/appeal-topics/{id}</c>.
/// </summary>
internal sealed class UpdateAppealTopicEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Changes a topic (409 <c>appeal_topic_taken</c>).
    /// </summary>
    /// <param name="id">The topic.</param>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AppealTopicRequestDto body,
        IRequestHandler<UpdateAppealTopicCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateAppealTopicCommand(id, body.Name, body.SortOrder ?? 0, body.IsActive ?? true), cancellationToken)).ToNoContent();
}
