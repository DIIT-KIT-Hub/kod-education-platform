using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Resolutions.Persistence;

/// <summary>
/// The resolutions in the organization's database.
/// </summary>
internal static class ResolutionsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the resolutions.
        /// </summary>
        public DbSet<Resolution> Resolutions => db.Set<Resolution>();

        /// <summary>
        /// Gets the parts of people in the resolutions.
        /// </summary>
        public DbSet<ResolutionAssignee> ResolutionAssignees => db.Set<ResolutionAssignee>();

        /// <summary>
        /// Gets the changes of the last days of resolutions.
        /// </summary>
        public DbSet<ResolutionDueChange> ResolutionDueChanges => db.Set<ResolutionDueChange>();

        /// <summary>
        /// Gets the changes of the control of resolutions.
        /// </summary>
        public DbSet<ResolutionControlChange> ResolutionControlChanges => db.Set<ResolutionControlChange>();

        /// <summary>
        /// Gets the signatures of the authors of resolutions.
        /// </summary>
        public DbSet<ResolutionSignature> ResolutionSignatures => db.Set<ResolutionSignature>();

        /// <summary>
        /// Gets the marks of the reminders.
        /// </summary>
        public DbSet<ResolutionNotice> ResolutionNotices => db.Set<ResolutionNotice>();
    }
}
