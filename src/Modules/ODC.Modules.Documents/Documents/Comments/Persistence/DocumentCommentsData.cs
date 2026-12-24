using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Comments.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Comments.Persistence;

/// <summary>
/// The set of the comments to documents.
/// </summary>
internal static class DocumentCommentsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the comments to documents.
        /// </summary>
        public DbSet<DocumentComment> DocumentComments => db.Set<DocumentComment>();
    }
}
