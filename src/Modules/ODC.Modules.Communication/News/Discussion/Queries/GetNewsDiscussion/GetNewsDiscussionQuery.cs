using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Discussion.Queries.GetNewsDiscussion;

/// <summary>
/// The request.
/// </summary>
/// <param name="ArticleId">The article.</param>
/// <param name="Page">The 1-based page of threads.</param>
/// <param name="PageSize">The threads per page.</param>
/// <param name="Sort">The order of the threads.</param>
[RequirePermission(Permissions.News.View)]
public sealed record GetNewsDiscussionQuery(Guid ArticleId, int Page, int PageSize, CommentSort Sort) : IQuery<Result<NewsDiscussionDto>>;
