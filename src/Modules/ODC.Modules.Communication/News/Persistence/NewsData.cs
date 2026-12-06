using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.News.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Communication.News.Persistence;

/// <summary>
/// The Communication module's sets of the database contexts (internal: no other module reads them).
/// </summary>
internal static class NewsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the news articles.
        /// </summary>
        public DbSet<NewsArticle> NewsArticles => db.Set<NewsArticle>();

        /// <summary>
        /// Gets the comments of the discussions.
        /// </summary>
        public DbSet<NewsComment> NewsComments => db.Set<NewsComment>();

        /// <summary>
        /// Gets the reactions to articles and comments.
        /// </summary>
        public DbSet<NewsReaction> NewsReactions => db.Set<NewsReaction>();

        /// <summary>
        /// Gets who read which article.
        /// </summary>
        public DbSet<NewsView> NewsViews => db.Set<NewsView>();
    }

    extension(MasterDbContext db)
    {
        /// <summary>
        /// Gets the index of the news of the whole cabinet.
        /// </summary>
        public DbSet<GeneralArticle> GeneralArticles => db.Set<GeneralArticle>();
    }
}
