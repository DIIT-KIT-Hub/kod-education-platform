using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Discussion.Queries.GetNewsReplies;

/// <summary>
/// The request.
/// </summary>
/// <param name="ArticleId">The article.</param>
/// <param name="ThreadId">The top-level comment of the thread.</param>
/// <param name="After">Where the part begins (<see cref="NewsCommentDto.MoreAfter"/>).</param>
[NoPermission("The news are the cabinet's own: every signed-in person reads the discussions of the published ones.")]
public sealed record GetNewsRepliesQuery(Guid ArticleId, Guid ThreadId, string After) : IQuery<Result<NewsRepliesDto>>;
