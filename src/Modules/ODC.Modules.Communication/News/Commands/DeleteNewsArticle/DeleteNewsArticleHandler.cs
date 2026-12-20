using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Commands.DeleteNewsArticle;

/// <summary>
/// Deletes the article when it is in the scope; the image files go after the save.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="desk">The shared news rules.</param>
/// <param name="media">The image library.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="domainEvents">Tells that the article is gone.</param>
internal sealed class DeleteNewsArticleHandler(OrganizationDbContext db, NewsService desk, MediaLibrary media, IAuditLogger audit, DomainEvents domainEvents) : IRequestHandler<DeleteNewsArticleCommand, Result>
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

        if (!NewsService.CanManage(article, await desk.GetManageScopeAsync(cancellationToken)))
        {
            return Error.Forbidden(Texts.T(NewsService.OutsideScopeMessage));
        }

        foreach (var image in await media.Files.Where(m => m.NewsArticleId == request.Id).ToListAsync(cancellationToken))
        {
            media.Remove(image);
        }

        db.NewsArticles.Remove(article);
        domainEvents.Raise(new ItemDeleted(article.Id));
        audit.Add(AuditActions.NewsDeleted, nameof(NewsArticle), article.Id.ToString(), $"Видалено «{article.Title}»");
        await db.SaveChangesAsync(cancellationToken);
        await media.SaveChangesAsync(cancellationToken);
        await desk.UpdateIndexAsync(article, deleted: true, cancellationToken);
        return Result.Success();
    }
}
