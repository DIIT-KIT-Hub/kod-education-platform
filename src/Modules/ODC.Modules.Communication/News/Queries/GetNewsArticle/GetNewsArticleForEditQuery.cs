using ODC.Modules.Communication.News.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Queries.GetNewsArticle;

/// <summary>
/// An article for editing (drafts included).
/// </summary>
/// <param name="Id">The article.</param>
[RequirePermission(Permissions.News.Manage)]
public sealed record GetNewsArticleForEditQuery(Guid Id) : IQuery<Result<NewsArticleDto>>;
