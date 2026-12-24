using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.DocumentTypes.Persistence;

/// <summary>
/// The sets of the document types in the organization's database.
/// </summary>
internal static class DocumentTypesData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the types of documents.
        /// </summary>
        public DbSet<DocumentType> DocumentTypes => db.Set<DocumentType>();
    }
}
