using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Reactions;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Queries.GetNewsDiscussion;

/// <summary>
/// Reads the page of threads; whoever reads the discussion has seen the replies they were told about.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="access">The discussion rights.</param>
/// <param name="domainEvents">Raises what the user has seen (their notifications about it are done).</param>
internal sealed class GetNewsDiscussionHandler(MasterDbContext db, ICurrentUser currentUser, DiscussionAccess access, DomainEvents domainEvents) : IRequestHandler<GetNewsDiscussionQuery, Result<NewsDiscussionDto>>
{
    /// <inheritdoc />
    public async Task<Result<NewsDiscussionDto>> HandleAsync(GetNewsDiscussionQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var articleId = request.ArticleId;
        var rights = await access.GetRightsAsync(articleId, cancellationToken);
        if (rights is null)
        {
            return DiscussionAccess.ArticleNotFound();
        }

        var me = currentUser.Id;
        var pageSize = Math.Clamp(request.PageSize, 1, DiscussionAccess.MaxPageSize);
        var page = Math.Max(1, request.Page);

        // A deleted top-level comment stays only as a placeholder of a branch that still has replies.
        var threads = db.NewsComments
            .Where(c => c.ArticleId == articleId && c.ParentId == null)
            .Where(c => !c.IsDeleted || db.Set<NewsComment>().Any(r => r.RootId == c.Id && r.Id != c.Id && !r.IsDeleted));
        var threadCount = await threads.CountAsync(cancellationToken);
        var ordered = (request.Sort switch
        {
            CommentSort.Oldest => threads.OrderBy(static c => c.CreatedAt),
            CommentSort.Newest => threads.OrderByDescending(static c => c.CreatedAt),
            _ => threads
                .OrderByDescending(c => db.Set<NewsReaction>().Count(r => r.CommentId == c.Id)
                    + db.Set<NewsComment>().Count(r => r.RootId == c.Id && r.Id != c.Id && !r.IsDeleted))
                .ThenBy(static c => c.CreatedAt),
        }).ThenById();
        var roots = await Rows(ordered.Skip((page - 1) * pageSize).Take(pageSize)).ToListAsync(cancellationToken);

        // Every branch of the page in one query: the replies know the top-level comment of their thread.
        var rootIds = roots.ConvertAll(static c => c.Id);
        var replies = await Rows(db.NewsComments
                .Where(c => c.ArticleId == articleId && c.ParentId != null && rootIds.Contains(c.RootId))
                .OrderBy(static c => c.CreatedAt)
                .ThenById())
            .ToListAsync(cancellationToken);

        var commentIds = rootIds.Concat(replies.Select(static r => r.Id)).ToList();
        var counts = await db.NewsReactions
            .Where(r => r.ArticleId == articleId && (r.CommentId == null || commentIds.Contains(r.CommentId.Value)))
            .GroupBy(static r => new { r.CommentId, r.Kind })
            .Select(static g => new { g.Key.CommentId, g.Key.Kind, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var mine = me is { } user
            ? await db.NewsReactions
                .Where(r => r.ArticleId == articleId && r.UserId == user)
                .Select(static r => new { r.CommentId, r.Kind })
                .ToDictionaryAsync(static r => r.CommentId ?? Guid.Empty, static r => (ReactionKind?)r.Kind, cancellationToken)
            : [];

        ReactionSummaryDto SummaryOf(Guid? target) => ReactionSummaryDto.From(
            counts.Where(c => c.CommentId == target).Select(static c => new ReactionCountDto(c.Kind, c.Count)),
            mine.GetValueOrDefault(target ?? Guid.Empty));

        var children = replies.ToLookup(static r => r.ParentId);
        var authors = roots.Concat(replies).ToDictionary(static r => r.Id, static r => new UserRefDto(r.AuthorId, FullName(r), r.PhotoId));

        // Builds a branch; a deleted comment is kept only while replies under it remain.
        NewsCommentDto? Build(NewsCommentRow row)
        {
            var branch = children[row.Id].Select(Build).OfType<NewsCommentDto>().ToList();
            if (row.IsDeleted && branch.Count == 0)
            {
                return null;
            }

            return new NewsCommentDto(
                row.Id,
                row.ParentId,
                row.ParentId is { } parent ? authors.GetValueOrDefault(parent) : null,
                row.Depth,
                authors[row.Id],
                row.IsDeleted ? string.Empty : row.Body,
                row.CreatedAt,
                row.EditedAt,
                row.IsDeleted,
                SummaryOf(row.Id),
                !row.IsDeleted && row.AuthorId == me,
                !row.IsDeleted && (row.AuthorId == me || rights.CanModerate),
                branch.Sum(static reply => reply.ReplyCount + (reply.IsDeleted ? 0 : 1)),
                branch);
        }

        var comments = roots.Select(Build).OfType<NewsCommentDto>().ToList();
        var commentCount = await db.NewsComments.CountAsync(c => c.ArticleId == articleId && !c.IsDeleted, cancellationToken);
        if (me is { } reader)
        {
            domainEvents.Raise(new ItemSeen(reader, articleId));
        }

        return new NewsDiscussionDto(SummaryOf(null), comments, commentCount, threadCount, page, pageSize, request.Sort, rights.CanReact, rights.CanComment);
    }

    /// <summary>
    /// Projects comments for display (filtering happens before, on the entity).
    /// </summary>
    /// <param name="comments">The filtered and ordered comments.</param>
    /// <returns>The rows.</returns>
    private static IQueryable<NewsCommentRow> Rows(IQueryable<NewsComment> comments) => comments
        .Select(static c => new NewsCommentRow(
            c.Id,
            c.ParentId,
            c.Depth,
            c.AuthorId,
            c.Author!.LastName,
            c.Author.FirstName,
            c.Author.MiddleName,
            c.Author.PhotoId,
            c.Body,
            c.CreatedAt,
            c.EditedAt,
            c.IsDeleted));

    /// <summary>
    /// Builds the full name of a comment author.
    /// </summary>
    /// <param name="row">The comment row.</param>
    /// <returns>The full name.</returns>
    private static string FullName(NewsCommentRow row)
        => row.MiddleName is null ? $"{row.LastName} {row.FirstName}" : $"{row.LastName} {row.FirstName} {row.MiddleName}";
}
