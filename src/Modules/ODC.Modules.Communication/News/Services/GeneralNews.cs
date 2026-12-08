using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Communication.News.Services;

/// <summary>
/// The news of the whole cabinet across organizations: keeps their index in the master database
/// (<see cref="GeneralArticle"/>) and reads the ones other organizations hold.
/// </summary>
/// <param name="master">The master database (the index).</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs reads in other organizations.</param>
internal sealed class GeneralNews(MasterDbContext master, OrganizationContext organization, OrganizationRegistry registry, OrganizationScopes scopes)
{
    /// <summary>
    /// Rebuilds the index from the databases of every organization (at the start).
    /// </summary>
    /// <param name="master">The master database.</param>
    /// <param name="organizations">The organizations.</param>
    /// <param name="scopes">Runs reads in an organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task RebuildAsync(MasterDbContext master, IReadOnlyList<Organization> organizations, OrganizationScopes scopes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        ArgumentNullException.ThrowIfNull(organizations);
        ArgumentNullException.ThrowIfNull(scopes);
        var wanted = new Dictionary<Guid, GeneralArticle>();
        var unread = new HashSet<Guid>();
        foreach (var other in organizations)
        {
            var (done, published) = await scopes.TryRunAsync(
                other,
                services => services.GetRequiredService<OrganizationDbContext>().NewsArticles.AsNoTracking()
                    .Where(static a => a.OrganizationId == null && a.PublishedAt != null)
                    .Select(a => new GeneralArticle(a.Id, other.Id, a.PublishedAt!.Value))
                    .ToListAsync(cancellationToken),
                cancellationToken);
            if (!done)
            {
                unread.Add(other.Id);
                continue;
            }

            foreach (var article in published!)
            {
                wanted[article.ArticleId] = article;
            }
        }

        var existing = await master.GeneralArticles.ToListAsync(cancellationToken);

        // A suspended organization's database is locked, and one that is behind or down could not be read: their news
        // stay in the index as they were (the list skips organizations that are not ready).
        var locked = unread;
        foreach (var entry in existing.Where(e => locked.Contains(e.OrganizationId)))
        {
            wanted[entry.ArticleId] = new GeneralArticle(entry.ArticleId, entry.OrganizationId, entry.PublishedAt);
        }

        master.GeneralArticles.RemoveRange(existing.Where(e => !wanted.ContainsKey(e.ArticleId) || wanted[e.ArticleId].OrganizationId != e.OrganizationId));
        foreach (var entry in existing.Where(e => wanted.TryGetValue(e.ArticleId, out var w) && w.OrganizationId == e.OrganizationId))
        {
            entry.Republish(wanted[entry.ArticleId].PublishedAt);
        }

        var kept = existing.Where(e => wanted.TryGetValue(e.ArticleId, out var w) && w.OrganizationId == e.OrganizationId).Select(static e => e.ArticleId).ToHashSet();
        master.GeneralArticles.AddRange(wanted.Values.Where(w => !kept.Contains(w.ArticleId)));
        await master.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Brings the index in line with an article after it was saved or deleted.
    /// </summary>
    /// <param name="article">The article.</param>
    /// <param name="deleted">Whether it was deleted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task SyncAsync(NewsArticle article, bool deleted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(article);
        var here = organization.Require().Id;
        var entry = await master.GeneralArticles.FirstOrDefaultAsync(a => a.ArticleId == article.Id, cancellationToken);
        if (!deleted && article.OrganizationId is null && article.PublishedAt is { } published)
        {
            if (entry is null)
            {
                master.GeneralArticles.Add(new GeneralArticle(article.Id, here, published));
            }
            else
            {
                entry.Republish(published);
            }
        }
        else if (entry is not null)
        {
            master.GeneralArticles.Remove(entry);
        }
        else
        {
            return;
        }

        await master.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Counts the other organizations that hold news of the whole cabinet (the databases a list of news is merged from).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many there are.</returns>
    public async Task<int> CountOthersAsync(CancellationToken cancellationToken) => (await OthersAsync(cancellationToken)).Count;

    /// <summary>
    /// Reads from every other organization that holds news of the whole cabinet. The index only names the
    /// organizations (one row each, however many articles they hold); an organization's own database decides which of
    /// its articles are news of the whole cabinet (published, written for no organization), so the read is bounded by
    /// what the caller takes from each of them and the index's size never reaches the request.
    /// </summary>
    /// <typeparam name="T">What one organization gives.</typeparam>
    /// <param name="read">The read, given the organization's database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results with their organizations.</returns>
    public async Task<List<Gathered<T>>> ReadFromOthersAsync<T>(Func<OrganizationDbContext, Task<T>> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);
        var result = new List<Gathered<T>>();
        foreach (var id in await OthersAsync(cancellationToken))
        {
            if (await registry.FindAsync(id, cancellationToken) is not { } other)
            {
                continue;
            }

            if (await scopes.TryRunAsync(other, services => read(services.GetRequiredService<OrganizationDbContext>()), cancellationToken) is (true, var value))
            {
                result.Add(new Gathered<T>(other, value!));
            }
        }

        return result;
    }

    /// <summary>
    /// Names the other organizations the index lists (one row per organization: the index of an organization with
    /// thousands of articles is not read).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations' identifiers.</returns>
    private Task<List<Guid>> OthersAsync(CancellationToken cancellationToken)
    {
        var here = organization.Current?.Id;
        return master.GeneralArticles.AsNoTracking()
            .Where(a => a.OrganizationId != here)
            .Select(static a => a.OrganizationId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }
}
