using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Persistence;

/// <summary>
/// The Documents module's sets of the database contexts (internal: no other module reads them).
/// </summary>
internal static class DocumentsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the documents.
        /// </summary>
        public DbSet<Document> Documents => db.Set<Document>();

        /// <summary>
        /// Gets the signers of the documents' routes.
        /// </summary>
        public DbSet<DocumentSigner> DocumentSigners => db.Set<DocumentSigner>();

        /// <summary>
        /// Gets the steps of the documents' routes addressed to positions and groups.
        /// </summary>
        public DbSet<DocumentRouteAddress> DocumentRouteAddresses => db.Set<DocumentRouteAddress>();

        /// <summary>
        /// Gets the signatures of the documents.
        /// </summary>
        public DbSet<DocumentSignature> DocumentSignatures => db.Set<DocumentSignature>();

        /// <summary>
        /// Gets the signatures that stopped counting.
        /// </summary>
        public DbSet<AnnulledSignature> AnnulledSignatures => db.Set<AnnulledSignature>();

        /// <summary>
        /// Gets the documents as they were last sent, while their authors correct them.
        /// </summary>
        public DbSet<SentVersion> SentVersions => db.Set<SentVersion>();

        /// <summary>
        /// Gets the tags of the documents.
        /// </summary>
        public DbSet<DocumentTag> DocumentTags => db.Set<DocumentTag>();

        /// <summary>
        /// Gets the tags of the documents as they were last sent.
        /// </summary>
        public DbSet<SentVersionTag> SentVersionTags => db.Set<SentVersionTag>();
    }
}
