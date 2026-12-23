using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.Reactions.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Commands.ReactToNews;

/// <summary>
/// Adds, changes or removes the reaction and tells the article's open pages.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="access">The discussion rights.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ReactToNewsHandler(MasterDbContext db, ICurrentUser currentUser, DiscussionAccess access, TimeProvider timeProvider)
    : IRequestHandler<ReactToNewsCommand, Result<ReactionSummaryDto>>
{
    /// <inheritdoc />
    public async Task<Result<ReactionSummaryDto>> HandleAsync(ReactToNewsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (articleId, commentId, kind) = (request.ArticleId, request.CommentId, request.Kind);
        var rights = await access.GetRightsAsync(articleId, cancellationToken);
        if (rights is null || currentUser.Id is not { } me)
        {
            return DiscussionAccess.ArticleNotFound();
        }

        if (!rights.CanReact || !Enum.IsDefined(kind))
        {
            return Error.Validation(Texts.T("Реакції доступні лише для опублікованих новин."));
        }

        if (commentId is { } target && !await db.NewsComments.AnyAsync(c => c.Id == target && c.ArticleId == articleId && !c.IsDeleted, cancellationToken))
        {
            return DiscussionAccess.CommentNotFound();
        }

        var existing = await db.NewsReactions.FirstOrDefaultAsync(r => r.ArticleId == articleId && r.CommentId == commentId && r.UserId == me, cancellationToken);
        if (existing is null)
        {
            db.NewsReactions.Add(new NewsReaction(articleId, commentId, me, kind, timeProvider.GetUtcNow()));
        }
        else if (existing.Kind == kind)
        {
            db.NewsReactions.Remove(existing);
        }
        else
        {
            existing.Change(kind, timeProvider.GetUtcNow());
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsRace(exception))
        {
            // A double click from two tabs: the other request has already saved the reaction.
            db.DiscardChanges();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsForeignKeyViolation(exception))
        {
            // The article or the comment was deleted meanwhile.
            db.DiscardChanges();
            return commentId is null ? DiscussionAccess.ArticleNotFound() : DiscussionAccess.CommentNotFound();
        }

        var counts = await db.NewsReactions
            .Where(r => r.ArticleId == articleId && r.CommentId == commentId)
            .GroupBy(static r => r.Kind)
            .Select(static g => new ReactionCountDto(g.Key, g.Count()))
            .ToListAsync(cancellationToken);
        var mine = await db.NewsReactions
            .Where(r => r.ArticleId == articleId && r.CommentId == commentId && r.UserId == me)
            .Select(static r => (ReactionKind?)r.Kind)
            .FirstOrDefaultAsync(cancellationToken);
        return ReactionSummaryDto.From(counts, mine);
    }
}
