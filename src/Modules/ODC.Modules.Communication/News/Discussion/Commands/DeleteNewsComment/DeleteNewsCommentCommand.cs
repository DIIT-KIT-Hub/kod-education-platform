using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Discussion.Commands.DeleteNewsComment;

/// <summary>
/// The request.
/// </summary>
/// <param name="ArticleId">The article.</param>
/// <param name="CommentId">The comment.</param>
[RequirePermission(Permissions.News.View)]
public sealed record DeleteNewsCommentCommand(Guid ArticleId, Guid CommentId) : ICommand<Result>;
