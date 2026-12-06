using ODC.Modules.Communication.News.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Queries.GetNewsArticle;

/// <summary>
/// An article for reading.
/// </summary>
/// <param name="Slug">The address of the article.</param>
[RequirePermission(Permissions.News.View)]
public sealed record GetNewsArticleBySlugQuery(string Slug) : IQuery<Result<NewsArticleDto>>;
