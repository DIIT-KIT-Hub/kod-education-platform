using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Substitution.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Substitution.Persistence;

/// <summary>
/// The sets of the substitution in the organization's database.
/// </summary>
internal static class SubstitutionData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the absences of members.
        /// </summary>
        public DbSet<MemberAbsence> MemberAbsences => db.Set<MemberAbsence>();
    }
}
