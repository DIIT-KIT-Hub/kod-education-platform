using ODC.Modules.Communication.News.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Queries.GetNewsArticle;

/// <summary>
/// An article for reading.
/// </summary>
/// <param name="Slug">The address of the article.</param>
[NoPermission("The news are the cabinet's own: every signed-in person reads the published ones; the handler shows drafts only to news.manage.")]
public sealed record GetNewsArticleBySlugQuery(string Slug) : IQuery<Result<NewsArticleDto>>;
