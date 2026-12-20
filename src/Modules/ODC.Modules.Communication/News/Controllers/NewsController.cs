using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Queries;
using ODC.Modules.Communication.News.Commands.CreateNewsArticle;
using ODC.Modules.Communication.News.Commands.DeleteNewsArticle;
using ODC.Modules.Communication.News.Commands.RecordNewsView;
using ODC.Modules.Communication.News.Commands.UpdateNewsArticle;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.News.Queries.GetNewsArticle;
using ODC.Modules.Communication.News.Queries.ListNewsOrganizations;
using ODC.Modules.People.Contracts.Queries;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Controllers;

/// <summary>
/// The news: reading them, and writing them for the people who manage them.
/// </summary>
[Route("api/v1/news")]
[RequirePermission(Permissions.News.View)]
internal sealed class NewsController : ApiControllerBase
{
    /// <summary>
    /// Lists published news (managers may include drafts).
    /// </summary>
    /// <param name="query">The filters and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    public async Task<Results<Ok<PagedResult<NewsListItemDto>>, ProblemHttpResult>> ListNewsAsync(
        [FromQuery] ListNewsQuery query,
        IRequestHandler<ListNewsQuery, Result<PagedResult<NewsListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();

    /// <summary>
    /// Gets the organizations the user publishes news for; <c>cabinetWide</c> tells whether news for the whole cabinet
    /// (no organization) are allowed too.
    /// </summary>
    /// <param name="unitOptions">Lists the units of a permission scope.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations.</returns>
    [HttpGet("organizations")]
    [RequirePermission(Permissions.News.Manage)]
    public async Task<Ok<NewsOrganizationsResponseDto>> ListNewsOrganizationsAsync(
        IRequestHandler<ListUnitOptionsQuery, IReadOnlyList<UnitOptionDto>> unitOptions,
        CancellationToken cancellationToken)
    {
        var options = await unitOptions.HandleAsync(new ListUnitOptionsQuery(Permissions.News.Manage), cancellationToken);
        return TypedResults.Ok(new NewsOrganizationsResponseDto([.. options.Where(static unit => unit.IsOrganization)], User.HasPermission(Permissions.Administration.AllOrganizations)));
    }

    /// <summary>
    /// Gets an article by its slug.
    /// </summary>
    /// <param name="slug">The address of the article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The article or the problem.</returns>
    [HttpGet("{slug}")]
    public async Task<Results<Ok<NewsArticleDto>, ProblemHttpResult>> GetNewsArticleBySlugAsync(
        string slug,
        IRequestHandler<GetNewsArticleBySlugQuery, Result<NewsArticleDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetNewsArticleBySlugQuery(slug), cancellationToken)).ToOk();

    /// <summary>
    /// Gets an article for editing (drafts included) by its identifier.
    /// </summary>
    /// <param name="id">The article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The article or the problem.</returns>
    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.News.Manage)]
    public async Task<Results<Ok<NewsArticleDto>, ProblemHttpResult>> GetNewsArticleForEditAsync(
        Guid id,
        IRequestHandler<GetNewsArticleForEditQuery, Result<NewsArticleDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetNewsArticleForEditQuery(id), cancellationToken)).ToOk();

    /// <summary>
    /// Creates an article.
    /// </summary>
    /// <param name="article">The article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    [HttpPost]
    [RequirePermission(Permissions.News.Manage)]
    public async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> CreateNewsArticleAsync(
        NewsRequestDto article,
        IRequestHandler<CreateNewsArticleCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateNewsArticleCommand(article.ToCommand()), cancellationToken)).ToCreated(static id => $"{ApiRoot}/news/{id}");

    /// <summary>
    /// Replaces an article.
    /// </summary>
    /// <param name="id">The article.</param>
    /// <param name="article">The new data.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.News.Manage)]
    public async Task<Results<NoContent, ProblemHttpResult>> UpdateNewsArticleAsync(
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
    [HttpPut("{id:guid}/cover")]
    [RequirePermission(Permissions.News.Manage)]
    [RequestSizeLimit(FileRules.MaxImageSize + (64 * 1024))]
    public async Task<Results<NoContent, ProblemHttpResult>> UpdateNewsCoverAsync(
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

    /// <summary>
    /// Deletes an article.
    /// </summary>
    /// <param name="id">The article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.News.Manage)]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteNewsArticleAsync(
        Guid id,
        IRequestHandler<DeleteNewsArticleCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteNewsArticleCommand(id), cancellationToken)).ToNoContent();

    /// <summary>
    /// Records that the current user opened a published article (once per reader).
    /// </summary>
    /// <param name="id">The article.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The view counter.</returns>
    [HttpPost("{id:guid}/views")]
    public async Task<Results<Ok<NewsViewCountDto>, ProblemHttpResult>> RecordNewsViewAsync(
        Guid id,
        IRequestHandler<RecordNewsViewCommand, Result<NewsViewCountDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RecordNewsViewCommand(id), cancellationToken)).ToOk();
}
