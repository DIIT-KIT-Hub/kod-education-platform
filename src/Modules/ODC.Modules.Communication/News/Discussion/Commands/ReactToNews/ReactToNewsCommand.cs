using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.Reactions.Domain;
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
[NoPermission("The news are the cabinet's own: every signed-in person reacts to the published ones.")]
public sealed record ReactToNewsCommand(Guid ArticleId, Guid? CommentId, ReactionKind Kind) : ICommand<Result<ReactionSummaryDto>>;
