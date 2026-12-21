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
/// Validates the text and saves the article with its images.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared news rules.</param>
/// <param name="sanitizer">The rich text sanitizer.</param>
/// <param name="media">The image library.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class CreateNewsArticleHandler(
    MasterDbContext db,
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

        var html = sanitizer.Sanitize(command.Body);
        if (sanitizer.IsEmpty(html))
        {
            return Error.Validation(Texts.T("Напишіть текст новини."));
        }

        var category = await desk.FindCategoryAsync(command.Category, cancellationToken);
        if (!category.IsSuccess)
        {
            return category.Error;
        }

        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var slug = await desk.CreateUniqueSlugAsync(command.Title, cancellationToken);
            var article = new NewsArticle(slug, command.Title, command.Summary, html, NewsBodyFormat.Html, category.Value, me);
            article.Update(command.Title, command.Summary, html, category.Value, command.IsPinned, command.AllowComments);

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
            await media.SaveChangesAsync(cancellationToken);
            return article.Id;
        });
    }
}
