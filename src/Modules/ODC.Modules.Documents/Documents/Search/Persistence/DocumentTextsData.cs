using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Search.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Search.Persistence;

/// <summary>
/// The set of the documents' texts.
/// </summary>
internal static class DocumentTextsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the texts of the documents' files.
        /// </summary>
        public DbSet<DocumentText> DocumentTexts => db.Set<DocumentText>();
    }
}
