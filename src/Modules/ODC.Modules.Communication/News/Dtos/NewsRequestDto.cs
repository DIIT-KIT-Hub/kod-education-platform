using System.ComponentModel.DataAnnotations;
using ODC.Modules.Communication.News.Domain;

namespace ODC.Modules.Communication.News.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/news</c> and <c>PUT /api/v1/news/{id}</c>.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="Summary">The lead.</param>
/// <param name="Body">The HTML body (sanitized by the server; images must be uploaded through <c>POST /api/v1/media</c>).</param>
/// <param name="Category">The code of the category (<c>GET /api/v1/news-categories</c>).</param>
/// <param name="IsPinned">Whether the article is pinned.</param>
/// <param name="Publish">Whether the article is published.</param>
/// <param name="RemoveCover">Whether to remove the cover image.</param>
/// <param name="AllowComments">Whether readers may comment.</param>
public sealed record NewsRequestDto(
    [Display(Name = "Заголовок")][Required][MaxLength(NewsArticle.TitleMaxLength)] string Title,
    [Display(Name = "Анонс")][Required][MaxLength(NewsArticle.SummaryMaxLength)] string Summary,
    [Display(Name = "Текст")][Required][MaxLength(NewsArticle.BodyMaxLength)] string Body,
    [Display(Name = "Категорія")][Required][MaxLength(NewsCategory.CodeMaxLength)] string Category,
    [Display(Name = "Закріпити новину")][Required] bool? IsPinned,
    [Display(Name = "Опублікувати")][Required] bool? Publish,
    bool RemoveCover,
    [Display(Name = "Дозволити коментарі")][Required] bool? AllowComments)
{
    /// <summary>
    /// Converts the request to an application command.
    /// </summary>
    /// <returns>The command.</returns>
    public SaveNewsCommand ToCommand() => new(Title, Summary, Body, Category, IsPinned!.Value, Publish!.Value, null, RemoveCover, AllowComments!.Value);
}
