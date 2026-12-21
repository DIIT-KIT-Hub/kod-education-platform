using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Commands.DeleteNewsArticle;

/// <summary>
/// Deletes the article with its images; the image files go after the save.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="media">The image library.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class DeleteNewsArticleHandler(MasterDbContext db, MediaLibrary media, IAuditLogger audit) : IRequestHandler<DeleteNewsArticleCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteNewsArticleCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var article = await db.NewsArticles.FirstOrDefaultAsync(a => a.Id == request.Id, cancellationToken);
        if (article is null)
        {
            return NewsService.NotFound();
        }

        foreach (var image in await media.Files.Where(m => m.NewsArticleId == request.Id).ToListAsync(cancellationToken))
        {
            media.Remove(image);
        }

        article.AnnounceDeletion();
        db.NewsArticles.Remove(article);
        audit.Add(AuditActions.NewsDeleted, nameof(NewsArticle), article.Id.ToString(), $"Видалено «{article.Title}»");
        await media.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
