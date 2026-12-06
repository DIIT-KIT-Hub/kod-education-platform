using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Commands.CreateNewsArticle;

/// <summary>
/// <c>POST /api/v1/news</c>.
/// </summary>
internal sealed class CreateNewsArticleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => NewsService.MapNews(api).MapPost(string.Empty, HandleAsync).RequirePermission(Permissions.News.Manage);

    /// <summary>
    /// Creates an article.
    /// </summary>
    /// <param name="article">The article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        NewsRequestDto article,
        IRequestHandler<CreateNewsArticleCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateNewsArticleCommand(article.ToCommand()), cancellationToken)).ToCreated(static id => $"{ApiEndpoints.Base}/news/{id}");
}
