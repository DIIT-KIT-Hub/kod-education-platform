using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Deadlines.Persistence;

/// <summary>
/// The sets of the deadlines in the organization's database.
/// </summary>
internal static class DeadlinesData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the changes of deadlines.
        /// </summary>
        public DbSet<DocumentDeadlineChange> DocumentDeadlineChanges => db.Set<DocumentDeadlineChange>();

        /// <summary>
        /// Gets the marks of the reminders.
        /// </summary>
        public DbSet<DocumentDeadlineNotice> DocumentDeadlineNotices => db.Set<DocumentDeadlineNotice>();
    }
}
