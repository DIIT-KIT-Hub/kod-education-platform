using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Links.Persistence;

/// <summary>
/// The links of documents in the organization's database.
/// </summary>
internal static class DocumentLinksData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the links between documents.
        /// </summary>
        public DbSet<DocumentLink> DocumentLinks => db.Set<DocumentLink>();
    }
}
