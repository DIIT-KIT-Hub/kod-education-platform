using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Commands.DeleteNewsArticle;

/// <summary>
/// <c>DELETE /api/v1/news/{id}</c>.
/// </summary>
internal sealed class DeleteNewsArticleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => NewsService.MapNews(api).MapDelete("{id:guid}", HandleAsync).RequirePermission(Permissions.News.Manage);

    /// <summary>
    /// Deletes an article.
    /// </summary>
    /// <param name="id">The article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<DeleteNewsArticleCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteNewsArticleCommand(id), cancellationToken)).ToNoContent();
}
