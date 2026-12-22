using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Discussion.Services;
using ODC.Modules.Communication.News.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Discussion.Queries.GetNewsReplies;

/// <summary>
/// Reads the next part of a long thread: the discussion itself answers only its first replies (audit RATE-05).
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="access">The discussion rights.</param>
/// <param name="reader">Reads the comments.</param>
internal sealed class GetNewsRepliesHandler(MasterDbContext db, DiscussionAccess access, DiscussionReader reader) : IRequestHandler<GetNewsRepliesQuery, Result<NewsRepliesDto>>
{
    /// <inheritdoc />
    public async Task<Result<NewsRepliesDto>> HandleAsync(GetNewsRepliesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (articleId, threadId) = (request.ArticleId, request.ThreadId);
        var rights = await access.GetRightsAsync(articleId, cancellationToken);
        if (rights is null)
        {
            return DiscussionAccess.ArticleNotFound();
        }

        if (!MomentCursor.TryParse(request.After, out var after))
        {
            return Error.Validation(Texts.T("Не вдалося визначити, з якого місця продовжити список. Оновіть сторінку."));
        }

        if (!await db.NewsComments.AnyAsync(c => c.Id == threadId && c.ArticleId == articleId && c.ParentId == null, cancellationToken))
        {
            return DiscussionAccess.CommentNotFound();
        }

        var (rows, more) = await reader.GetRepliesAfterAsync(articleId, threadId, after, cancellationToken);
        var comments = await reader.DescribeAsync(articleId, rows, rights, cancellationToken);
        return new NewsRepliesDto(rows.ConvertAll(row => comments.Map(row, 0, [], null)), more);
    }
}
