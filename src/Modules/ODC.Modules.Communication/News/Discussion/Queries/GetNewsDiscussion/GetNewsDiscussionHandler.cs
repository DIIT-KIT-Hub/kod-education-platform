using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Queries.GetNewsDiscussion;

/// <summary>
/// Reads the page of threads with the first replies of each; whoever reads the discussion has seen the replies they were
/// told about.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="access">The discussion rights.</param>
/// <param name="reader">Reads the comments.</param>
/// <param name="domainEvents">Raises what the user has seen (their notifications about it are done).</param>
internal sealed class GetNewsDiscussionHandler(MasterDbContext db, ICurrentUser currentUser, DiscussionAccess access, DiscussionReader reader, DomainEvents domainEvents) : IRequestHandler<GetNewsDiscussionQuery, Result<NewsDiscussionDto>>
{
    /// <summary>
    /// The largest page a client may ask for.
    /// </summary>
    private const int MaxPageSize = 50;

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
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);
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
        var roots = await DiscussionReader.Rows(ordered.Skip((page - 1) * pageSize).Take(pageSize)).ToListAsync(cancellationToken);
        var replies = await reader.GetFirstRepliesAsync(articleId, roots.ConvertAll(static c => c.Id), cancellationToken);
        var comments = await reader.DescribeAsync(articleId, [.. roots, .. replies.Rows], rights, cancellationToken);
        var children = replies.Rows.ToLookup(static r => r.ParentId);

        // Builds a branch; a deleted comment is kept only while replies under it remain (in a thread that goes on, they may
        // stand in its next part).
        NewsCommentDto? Build(NewsCommentRow row)
        {
            var branch = children[row.Id].Select(Build).OfType<NewsCommentDto>().ToList();
            var goesOn = replies.More.GetValueOrDefault(row.RootId);
            if (row.IsDeleted && branch.Count == 0 && goesOn is null)
            {
                return null;
            }

            return row.ParentId is null
                ? comments.Map(row, replies.Counts.GetValueOrDefault(row.Id), branch, goesOn)
                : comments.Map(row, branch.Sum(static reply => reply.ReplyCount + (reply.IsDeleted ? 0 : 1)), branch, null);
        }

        var tree = roots.Select(Build).OfType<NewsCommentDto>().ToList();
        var commentCount = await db.NewsComments.CountAsync(c => c.ArticleId == articleId && !c.IsDeleted, cancellationToken);
        if (me is { } person)
        {
            domainEvents.Raise(new ItemSeen(person, articleId));
        }

        return new NewsDiscussionDto(comments.SummaryOf(null), tree, commentCount, threadCount, page, pageSize, request.Sort, rights.CanReact, rights.CanComment);
    }
}
