using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Communication.News.Services;

/// <summary>
/// Answers who may see a news image by the rules of its article: everyone signed in for a published article, whoever
/// manages the news for a draft.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class NewsImageAccess(MasterDbContext db, ICurrentUser currentUser) : INewsImageAccess
{
    /// <inheritdoc />
    public Task<bool> CanSeeAsync(Guid articleId, CancellationToken cancellationToken)
    {
        var drafts = currentUser.Has(Permissions.News.Manage);
        return db.NewsArticles.AnyAsync(a => a.Id == articleId && (drafts || a.PublishedAt != null), cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> IsPublishedAsync(Guid articleId, CancellationToken cancellationToken)
        => db.NewsArticles.AnyAsync(a => a.Id == articleId && a.PublishedAt != null, cancellationToken);
}
