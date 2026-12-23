using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Commands.UpdateNewsArticle;

/// <summary>
/// <c>PUT /api/v1/news/{id}</c>.
/// </summary>
internal sealed class UpdateNewsArticleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.News.Manage);

    /// <summary>
    /// Replaces an article.
    /// </summary>
    /// <param name="id">The article.</param>
    /// <param name="article">The new data.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        NewsRequestDto article,
        IRequestHandler<UpdateNewsArticleCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateNewsArticleCommand(id, article.ToCommand()), cancellationToken)).ToNoContent();
}
