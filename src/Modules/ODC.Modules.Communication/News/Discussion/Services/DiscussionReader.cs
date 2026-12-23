using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.Reactions.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Communication.News.Discussion.Services;

/// <summary>
/// Reads the comments of a discussion for display. One answer never holds more than <see cref="MaxReplies"/> replies
/// (audit RATE-05): the threads of a page share them, and the rest of a long thread is read in parts.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class DiscussionReader(MasterDbContext db, ICurrentUser currentUser)
{
    /// <summary>
    /// The most replies of one answer.
    /// </summary>
    public const int MaxReplies = 500;

    /// <summary>
    /// Projects comments for display (filtering happens before, on the entity).
    /// </summary>
    /// <param name="comments">The filtered and ordered comments.</param>
    /// <returns>The rows.</returns>
    public static IQueryable<NewsCommentRow> Rows(IQueryable<NewsComment> comments) => comments
        .Select(static c => new NewsCommentRow(
            c.Id,
            c.ParentId,
            c.RootId,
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
    /// How many replies of each thread fit into one answer: all of them when they fit together, else the largest equal
    /// share, so one endless thread leaves the short ones whole.
    /// </summary>
    /// <param name="sizes">The number of replies of each thread.</param>
    /// <param name="budget">The most replies of the answer.</param>
    /// <returns>The most replies of one thread.</returns>
    public static int ShareOf(IReadOnlyCollection<int> sizes, int budget)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        var left = budget;
        var threads = sizes.Count;
        foreach (var size in sizes.Order())
        {
            var share = left / threads;
            if (size > share)
            {
                return share;
            }

            left -= size;
            threads--;
        }

        return budget;
    }

    /// <summary>
    /// Reads the first replies of the threads of a page.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="threads">The top-level comments.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The replies, oldest first, with what every thread holds.</returns>
    public async Task<FirstReplies> GetFirstRepliesAsync(Guid articleId, IReadOnlyCollection<Guid> threads, CancellationToken cancellationToken)
    {
        var sizes = await db.NewsComments
            .Where(c => c.ArticleId == articleId && c.ParentId != null && threads.Contains(c.RootId))
            .GroupBy(static c => c.RootId)
            .Select(static g => new { g.Key, All = g.Count(), Live = g.Count(c => !c.IsDeleted) })
            .ToListAsync(cancellationToken);
        if (sizes.Count == 0)
        {
            return new FirstReplies([], [], []);
        }

        var share = ShareOf(sizes.ConvertAll(static s => s.All), MaxReplies);
        var rows = await Rows(db.NewsComments
                .Where(root => threads.Contains(root.Id))
                .SelectMany(root => db.Set<NewsComment>()
                    .Where(c => c.ArticleId == articleId && c.RootId == root.Id && c.ParentId != null)
                    .OrderBy(c => c.CreatedAt)
                    .ThenBy(c => c.Id)
                    .Take(share))
                .OrderBy(static c => c.CreatedAt)
                .ThenBy(static c => c.Id))
            .ToListAsync(cancellationToken);

        var last = rows.GroupBy(static r => r.RootId).ToDictionary(static g => g.Key, static g => (Count: g.Count(), Row: g.Last()));
        var more = sizes
            .Where(s => last.TryGetValue(s.Key, out var read) && read.Count < s.All)
            .ToDictionary(static s => s.Key, s => CursorOf(last[s.Key].Row));
        return new FirstReplies(rows, sizes.ToDictionary(static s => s.Key, static s => s.Live), more);
    }

    /// <summary>
    /// Reads the next part of a thread.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="threadId">The top-level comment.</param>
    /// <param name="after">The last reply read before.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The replies, oldest first, and where the next part begins.</returns>
    public async Task<(List<NewsCommentRow> Rows, string? More)> GetRepliesAfterAsync(Guid articleId, Guid threadId, MomentCursor after, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(after);
        var (moment, id) = (after.Moment, after.Id);
        var rows = await Rows(db.NewsComments
                .Where(c => c.ArticleId == articleId && c.RootId == threadId && c.ParentId != null)
                .Where(c => EF.Functions.GreaterThan(ValueTuple.Create(c.CreatedAt, c.Id), ValueTuple.Create(moment, id)))
                .OrderBy(static c => c.CreatedAt)
                .ThenBy(static c => c.Id)
                .Take(MaxReplies + 1))
            .ToListAsync(cancellationToken);
        if (rows.Count <= MaxReplies)
        {
            return (rows, null);
        }

        rows.RemoveAt(MaxReplies);
        return (rows, CursorOf(rows[^1]));
    }

    /// <summary>
    /// Reads what stands beside the comments: their reactions, the reader's own ones and the authors they answer.
    /// </summary>
    /// <param name="articleId">The article.</param>
    /// <param name="rows">The comments.</param>
    /// <param name="rights">What the reader may do.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The descriptions.</returns>
    public async Task<CommentDescriptions> DescribeAsync(Guid articleId, IReadOnlyCollection<NewsCommentRow> rows, DiscussionAccess.Rights rights, CancellationToken cancellationToken)
    {
        var ids = rows.Select(static r => r.Id).ToList();
        var counts = await db.NewsReactions
            .Where(r => r.ArticleId == articleId && (r.CommentId == null || ids.Contains(r.CommentId.Value)))
            .GroupBy(static r => new { r.CommentId, r.Kind })
            .Select(static g => new { g.Key.CommentId, g.Key.Kind, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var me = currentUser.Id;
        var mine = me is { } user
            ? await db.NewsReactions
                .Where(r => r.ArticleId == articleId && r.UserId == user && (r.CommentId == null || ids.Contains(r.CommentId.Value)))
                .Select(static r => new { r.CommentId, r.Kind })
                .ToDictionaryAsync(static r => r.CommentId ?? Guid.Empty, static r => (ReactionKind?)r.Kind, cancellationToken)
            : [];

        // The comment answered may stand in an earlier part of the thread.
        var authors = rows.ToDictionary(static r => r.Id, static r => r.Author);
        var elsewhere = rows.Where(r => r.ParentId is { } parent && !authors.ContainsKey(parent)).Select(static r => r.ParentId!.Value).Distinct().ToList();
        if (elsewhere.Count > 0)
        {
            foreach (var parent in await Rows(db.NewsComments.Where(c => elsewhere.Contains(c.Id))).ToListAsync(cancellationToken))
            {
                authors[parent.Id] = parent.Author;
            }
        }

        return new CommentDescriptions(
            counts.ToLookup(static c => c.CommentId, static c => new ReactionCountDto(c.Kind, c.Count)),
            mine,
            authors,
            me,
            rights.CanModerate);
    }

    /// <summary>
    /// Where the part after a reply begins.
    /// </summary>
    /// <param name="row">The reply.</param>
    /// <returns>The cursor.</returns>
    private static string CursorOf(NewsCommentRow row) => new MomentCursor(row.CreatedAt, row.Id).ToString();

    /// <summary>
    /// The first replies of the threads of a page.
    /// </summary>
    /// <param name="Rows">The replies, oldest first.</param>
    /// <param name="Counts">The number of replies of each thread that has any (deleted ones excluded).</param>
    /// <param name="More">Where the next part of a thread that has more begins.</param>
    public sealed record FirstReplies(IReadOnlyList<NewsCommentRow> Rows, Dictionary<Guid, int> Counts, Dictionary<Guid, string> More);

    /// <summary>
    /// What stands beside the comments of one answer.
    /// </summary>
    /// <param name="counts">The reactions of each comment (<see langword="null"/>: of the article), counted once and looked up by the comment.</param>
    /// <param name="mine">The reader's own reactions.</param>
    /// <param name="authors">The authors by their comments.</param>
    /// <param name="me">The reader.</param>
    /// <param name="canModerate">Whether the reader may delete any comment.</param>
    public sealed class CommentDescriptions(
        ILookup<Guid?, ReactionCountDto> counts,
        Dictionary<Guid, ReactionKind?> mine,
        Dictionary<Guid, UserRefDto> authors,
        Guid? me,
        bool canModerate)
    {
        /// <summary>
        /// The reactions to a comment or to the article.
        /// </summary>
        /// <param name="target">The comment; <see langword="null"/> for the article.</param>
        /// <returns>The reactions.</returns>
        public ReactionSummaryDto SummaryOf(Guid? target) => ReactionSummaryDto.From(counts[target], mine.GetValueOrDefault(target ?? Guid.Empty));

        /// <summary>
        /// Builds the answer of one comment.
        /// </summary>
        /// <param name="row">The comment.</param>
        /// <param name="replyCount">The number of replies in its branch.</param>
        /// <param name="replies">The direct replies.</param>
        /// <param name="moreAfter">Where the next part of the thread begins.</param>
        /// <returns>The answer.</returns>
        public NewsCommentDto Map(NewsCommentRow row, int replyCount, IReadOnlyList<NewsCommentDto> replies, string? moreAfter)
        {
            ArgumentNullException.ThrowIfNull(row);
            return new NewsCommentDto(
                row.Id,
                row.ParentId,
                row.ParentId is { } parent ? authors.GetValueOrDefault(parent) : null,
                row.Depth,
                row.Author,
                row.IsDeleted ? string.Empty : row.Body,
                row.CreatedAt,
                row.EditedAt,
                row.IsDeleted,
                SummaryOf(row.Id),
                !row.IsDeleted && row.AuthorId == me,
                !row.IsDeleted && (row.AuthorId == me || canModerate),
                replyCount,
                replies,
                moreAfter);
        }
    }
}
