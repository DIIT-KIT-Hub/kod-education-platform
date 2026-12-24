using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Verification.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Verification.Persistence;

/// <summary>
/// The set of the public verification codes.
/// </summary>
internal static class DocumentVerificationData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the public verification codes of the documents.
        /// </summary>
        public DbSet<DocumentVerificationCode> DocumentVerificationCodes => db.Set<DocumentVerificationCode>();
    }
}
