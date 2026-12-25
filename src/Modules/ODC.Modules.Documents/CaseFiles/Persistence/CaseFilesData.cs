using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.CaseFiles.Persistence;

/// <summary>
/// The sets of the cases, their holds, the acts of destruction and what is left of destroyed documents.
/// </summary>
internal static class CaseFilesData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the cases.
        /// </summary>
        public DbSet<CaseFile> CaseFiles => db.Set<CaseFile>();

        /// <summary>
        /// Gets the legal holds.
        /// </summary>
        public DbSet<LegalHold> LegalHolds => db.Set<LegalHold>();

        /// <summary>
        /// Gets the acts of destruction.
        /// </summary>
        public DbSet<DestructionAct> DestructionActs => db.Set<DestructionAct>();

        /// <summary>
        /// Gets the records of destroyed documents.
        /// </summary>
        public DbSet<DestroyedDocument> DestroyedDocuments => db.Set<DestroyedDocument>();

        /// <summary>
        /// Gets the links to destroyed documents.
        /// </summary>
        public DbSet<DestroyedDocumentLink> DestroyedDocumentLinks => db.Set<DestroyedDocumentLink>();

        /// <summary>
        /// Gets the files still to be deleted from the storage.
        /// </summary>
        public DbSet<DestroyedFile> DestroyedFiles => db.Set<DestroyedFile>();

        /// <summary>
        /// Gets the checks of the stored files.
        /// </summary>
        public DbSet<DocumentIntegrityCheck> DocumentIntegrityChecks => db.Set<DocumentIntegrityCheck>();
    }
}
