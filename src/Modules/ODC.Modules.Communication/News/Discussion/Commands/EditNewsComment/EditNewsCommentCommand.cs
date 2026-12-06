using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Discussion.Commands.EditNewsComment;

/// <summary>
/// The request.
/// </summary>
/// <param name="ArticleId">The article.</param>
/// <param name="CommentId">The comment.</param>
/// <param name="Body">The new text.</param>
[RequirePermission(Permissions.News.View)]
public sealed record EditNewsCommentCommand(Guid ArticleId, Guid CommentId, string Body) : ICommand<Result>;
