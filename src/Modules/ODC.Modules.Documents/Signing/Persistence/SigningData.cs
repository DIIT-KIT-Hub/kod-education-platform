using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Signing.Persistence;

/// <summary>
/// The sets of the file signing tool in the organization's database.
/// </summary>
internal static class SigningData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the files signed with the file signing tool.
        /// </summary>
        public DbSet<SignedFile> SignedFiles => db.Set<SignedFile>();

        /// <summary>
        /// Gets the space saves under way hold.
        /// </summary>
        public DbSet<SignedFileReservation> SignedFileReservations => db.Set<SignedFileReservation>();
    }
}
