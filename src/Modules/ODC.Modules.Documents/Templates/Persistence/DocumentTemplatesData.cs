using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Templates.Persistence;

/// <summary>
/// The set of the templates in the organization's database.
/// </summary>
internal static class DocumentTemplatesData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the templates of documents.
        /// </summary>
        public DbSet<DocumentTemplate> DocumentTemplates => db.Set<DocumentTemplate>();
    }
}
