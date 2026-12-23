using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Communication.News.Commands.UpdateNewsArticle;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Queries.GetNewsArticle;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Commands.UpdateNewsCover;

/// <summary>
/// <c>PUT /api/v1/news/{id}/cover</c>.
/// </summary>
internal sealed class UpdateNewsCoverEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/cover", HandleAsync)
            .RequirePermission(Permissions.News.Manage)
            .LimitRequestSize(UploadRequestLimits.Image);

    /// <summary>
    /// Replaces the cover image (JPEG, PNG, WebP, AVIF or GIF up to 15 MB, stored as AVIF).
    /// </summary>
    /// <param name="id">The article.</param>
    /// <param name="file">The image.</param>
    /// <param name="current">Reads the article as it is.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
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
            article.Category.Code,
            article.IsPinned,
            article.PublishedAt is not null,
            new FileUpload(content, file.FileName, file.ContentType, file.Length),
            RemoveCover: false,
            article.AllowComments);
        return (await handler.HandleAsync(new UpdateNewsArticleCommand(id, command), cancellationToken)).ToNoContent();
    }
}
