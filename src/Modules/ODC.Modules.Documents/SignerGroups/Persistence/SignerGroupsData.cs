using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.SignerGroups.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.SignerGroups.Persistence;

/// <summary>
/// The sets of the groups of signers in the organization's database.
/// </summary>
internal static class SignerGroupsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the groups.
        /// </summary>
        public DbSet<SignerGroup> SignerGroups => db.Set<SignerGroup>();

        /// <summary>
        /// Gets the people of the groups.
        /// </summary>
        public DbSet<SignerGroupMember> SignerGroupMembers => db.Set<SignerGroupMember>();
    }
}
