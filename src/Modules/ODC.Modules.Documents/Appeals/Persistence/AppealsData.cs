using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Appeals.Persistence;

/// <summary>
/// The citizens' appeals in the organization's database.
/// </summary>
internal static class AppealsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the appeals.
        /// </summary>
        public DbSet<Appeal> Appeals => db.Set<Appeal>();

        /// <summary>
        /// Gets the received documents of the appeals.
        /// </summary>
        public DbSet<AppealFile> AppealFiles => db.Set<AppealFile>();

        /// <summary>
        /// Gets the topics.
        /// </summary>
        public DbSet<AppealTopic> AppealTopics => db.Set<AppealTopic>();

        /// <summary>
        /// Gets the days nobody works besides the weekends.
        /// </summary>
        public DbSet<NonWorkingDay> NonWorkingDays => db.Set<NonWorkingDay>();

        /// <summary>
        /// Gets the marks of the reminders.
        /// </summary>
        public DbSet<AppealNotice> AppealNotices => db.Set<AppealNotice>();
    }
}
