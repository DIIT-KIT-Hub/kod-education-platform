using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Views.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Views.Persistence;

/// <summary>
/// The set of the documents' views.
/// </summary>
internal static class DocumentViewsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets who opened the documents.
        /// </summary>
        public DbSet<DocumentView> DocumentViews => db.Set<DocumentView>();
    }
}
