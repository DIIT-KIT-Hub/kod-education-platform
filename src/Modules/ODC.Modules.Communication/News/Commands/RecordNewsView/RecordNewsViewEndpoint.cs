using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Commands.RecordNewsView;

/// <summary>
/// <c>POST /api/v1/news/{id}/views</c>.
/// </summary>
internal sealed class RecordNewsViewEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/views", HandleAsync)
            .WorksWhileReadOnly("a mark of what the person has read");

    /// <summary>
    /// Records that the current user opened a published article (once per reader).
    /// </summary>
    /// <param name="id">The article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The view counter.</returns>
    private static async Task<Results<Ok<NewsViewCountDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<RecordNewsViewCommand, Result<NewsViewCountDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RecordNewsViewCommand(id), cancellationToken)).ToOk();
}
