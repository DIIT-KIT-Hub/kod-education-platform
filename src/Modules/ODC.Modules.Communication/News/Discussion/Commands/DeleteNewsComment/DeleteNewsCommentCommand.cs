using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Discussion.Commands.DeleteNewsComment;

/// <summary>
/// The request.
/// </summary>
/// <param name="ArticleId">The article.</param>
/// <param name="CommentId">The comment.</param>
[NoPermission("The news are the cabinet's own: every signed-in person deletes their own comments; the handler lets news.manage delete anybody's.")]
public sealed record DeleteNewsCommentCommand(Guid ArticleId, Guid CommentId) : ICommand<Result>;
