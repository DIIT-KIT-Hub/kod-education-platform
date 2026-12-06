using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Communication.News.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Media;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.News.Commands.CreateNewsArticle;

/// <summary>
/// Validates the organization and the text and saves the article with its images.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared news rules.</param>
/// <param name="sanitizer">The rich text sanitizer.</param>
/// <param name="media">The image library.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class CreateNewsArticleHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    NewsService desk,
    IRichTextSanitizer sanitizer,
    MediaLibrary media,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<CreateNewsArticleCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateNewsArticleCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = request.Article;
        if (currentUser.Id is not { } me)
        {
            return Error.Forbidden();
        }

        if (await desk.ValidateOrganizationAsync(command.OrganizationId, await desk.GetManageScopeAsync(cancellationToken), cancellationToken) is { } organizationError)
        {
            return organizationError;
        }

        var html = sanitizer.Sanitize(command.Body);
        if (sanitizer.IsEmpty(html))
        {
            return Error.Validation(Texts.T("Напишіть текст новини."));
        }

        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var slug = await desk.CreateUniqueSlugAsync(command.Title, cancellationToken);
            var article = new NewsArticle(slug, command.Title, command.Summary, html, NewsBodyFormat.Html, command.Category, me);
            article.Update(command.Title, command.Summary, html, command.Category, command.IsPinned, command.AllowComments);
            article.AssignTo(command.OrganizationId);

            if (await desk.SetCoverAsync(article, command, me, cancellationToken) is { } coverError)
            {
                return coverError;
            }

            if (command.Publish)
            {
                article.Publish(timeProvider.GetUtcNow());
            }

            db.NewsArticles.Add(article);
            await desk.SyncImagesAsync(article, me, cancellationToken);
            audit.Add(AuditActions.NewsChanged, nameof(NewsArticle), article.Id.ToString(), $"Створено «{article.Title}»");
            await db.SaveChangesAsync(cancellationToken);
            await media.SaveChangesAsync(cancellationToken);
            await desk.UpdateIndexAsync(article, deleted: false, cancellationToken);
            return article.Id;
        });
    }
}
