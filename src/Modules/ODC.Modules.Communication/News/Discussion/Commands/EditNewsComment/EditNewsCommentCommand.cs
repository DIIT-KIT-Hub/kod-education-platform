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
[NoPermission("The news are the cabinet's own: every signed-in person edits their own comments (the handler checks the author).")]
public sealed record EditNewsCommentCommand(Guid ArticleId, Guid CommentId, string Body) : ICommand<Result>;
