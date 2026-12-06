using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Communication.News.Services;

/// <summary>
/// Answers who may see a news image by the rules of its article, read in the organization that holds it with the
/// person's own access there: a published article for those who read news there (a guest only the news of the whole
/// cabinet), a draft for those who manage it.
/// </summary>
/// <param name="master">The master database (the registry of organizations).</param>
/// <param name="schema">The schema an organization's database must have.</param>
/// <param name="across">Runs work in another organization.</param>
internal sealed class NewsImageAccess(MasterDbContext master, OrganizationSchema schema, IAcrossOrganizations across) : INewsImageAccess
{
    /// <inheritdoc />
    public async Task<bool> CanSeeAsync(Guid articleId, Guid organizationId, CancellationToken cancellationToken)
    {
        var organization = await master.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Id == organizationId, cancellationToken);
        if (organization is not { IsActive: true } || !schema.IsCurrent(organization))
        {
            return false;
        }

        var visible = false;
        await across.RunInAsync(organization, async services =>
        {
            if (!services.GetRequiredService<ICurrentUser>().Has(Permissions.News.View))
            {
                return;
            }

            var article = await services.GetRequiredService<OrganizationDbContext>().NewsArticles.AsNoTracking().FirstOrDefaultAsync(a => a.Id == articleId, cancellationToken);
            if (article is null || (services.GetRequiredService<OrganizationContext>().Access == OrganizationAccess.Guest && article.OrganizationId is not null))
            {
                return;
            }

            var desk = services.GetRequiredService<NewsService>();
            visible = article.IsPublished || NewsService.CanManage(article, await desk.GetManageScopeAsync(cancellationToken));
        });

        return visible;
    }
}
