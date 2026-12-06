using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Discussion.Commands.CommentOnNews;

/// <summary>
/// The request.
/// </summary>
/// <param name="ArticleId">The article.</param>
/// <param name="ParentId">The comment answered, or <see langword="null"/> for a top-level comment.</param>
/// <param name="Body">The text.</param>
[RequirePermission(Permissions.News.View)]
public sealed record CommentOnNewsCommand(Guid ArticleId, Guid? ParentId, string Body) : ICommand<Result<Guid>>;
