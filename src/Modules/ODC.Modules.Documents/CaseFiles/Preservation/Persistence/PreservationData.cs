using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Persistence;

/// <summary>
/// The sets of the evidence records.
/// </summary>
internal static class PreservationData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the evidence records of the cases.
        /// </summary>
        public DbSet<CaseEvidence> CaseEvidence => db.Set<CaseEvidence>();

        /// <summary>
        /// Gets the files the records cover.
        /// </summary>
        public DbSet<CaseEvidenceFile> CaseEvidenceFiles => db.Set<CaseEvidenceFile>();
    }
}
