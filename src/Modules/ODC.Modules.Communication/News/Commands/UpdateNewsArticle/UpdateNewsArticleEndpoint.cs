using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Queries.GetNewsArticle;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Commands.UpdateNewsArticle;

/// <summary>
/// <c>PUT /api/v1/news/{id}</c> and <c>PUT /api/v1/news/{id}/cover</c> (multipart).
/// </summary>
internal sealed class UpdateNewsArticleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var news = NewsService.MapNews(api);
        news.MapPut("{id:guid}", HandleAsync).RequirePermission(Permissions.News.Manage);
        news.MapPut("{id:guid}/cover", UpdateCoverAsync)
            .RequirePermission(Permissions.News.Manage)
            .WithMetadata(new RequestSizeLimitAttribute(FileRules.MaxImageSize + (64 * 1024)));
    }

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

    /// <summary>
    /// Replaces the cover image (JPEG, PNG, WebP, AVIF or GIF up to 15 MB, stored as AVIF).
    /// </summary>
    /// <param name="id">The article.</param>
    /// <param name="file">The image.</param>
    /// <param name="current">Reads the article as it is.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> UpdateCoverAsync(
        Guid id,
        IFormFile file,
        IRequestHandler<GetNewsArticleForEditQuery, Result<NewsArticleDto>> current,
        IRequestHandler<UpdateNewsArticleCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        var existing = await current.HandleAsync(new GetNewsArticleForEditQuery(id), cancellationToken);
        if (!existing.IsSuccess)
        {
            return existing.Error.ToProblem();
        }

        await using var content = file.OpenReadStream();
        var article = existing.Value;
        var command = new SaveNewsCommand(
            article.Title,
            article.Summary,
            article.BodyHtml,
            article.Category,
            article.IsPinned,
            article.PublishedAt is not null,
            new FileUpload(content, file.FileName, file.ContentType, file.Length),
            RemoveCover: false,
            article.Organization?.Id,
            article.AllowComments);
        return (await handler.HandleAsync(new UpdateNewsArticleCommand(id, command), cancellationToken)).ToNoContent();
    }
}
