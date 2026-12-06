using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Platform.Shared.Domain.Reactions;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Communication.News.Discussion.Commands.ReactToNews;

/// <summary>
/// The request.
/// </summary>
/// <param name="ArticleId">The article.</param>
/// <param name="CommentId">The comment, or <see langword="null"/> for the article itself.</param>
/// <param name="Kind">The reaction.</param>
[RequirePermission(Permissions.News.View)]
public sealed record ReactToNewsCommand(Guid ArticleId, Guid? CommentId, ReactionKind Kind) : ICommand<Result<ReactionSummaryDto>>;
