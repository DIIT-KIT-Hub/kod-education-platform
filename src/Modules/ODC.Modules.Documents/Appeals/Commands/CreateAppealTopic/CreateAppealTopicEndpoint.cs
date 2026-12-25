using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.CreateAppealTopic;

/// <summary>
/// <c>POST /api/v1/appeal-topics</c>.
/// </summary>
internal sealed class CreateAppealTopicEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequireRateLimiting(AppealRateLimitPolicies.Appeals);

    /// <summary>
    /// Adds a topic (409 <c>appeal_topic_taken</c>).
    /// </summary>
    /// <param name="body">What the user entered.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        AppealTopicRequestDto body,
        IRequestHandler<CreateAppealTopicCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateAppealTopicCommand(body.Name, body.SortOrder ?? 0), cancellationToken)).ToCreated(static created => $"{ApiRoutes.Root}/appeal-topics/{created}");
}
