using Microsoft.EntityFrameworkCore;
using ODC.Web.Infrastructure.Persistence;

namespace ODC.Web.Modules.Identity.Auth.Activation;

/// <summary>
/// The Identity module's sets of the database contexts (internal: no other module reads them).
/// </summary>
internal static class ActivationData
{
    extension(MasterDbContext db)
    {
        /// <summary>
        /// Gets the account activation challenges.
        /// </summary>
        public DbSet<ActivationChallenge> ActivationChallenges => db.Set<ActivationChallenge>();
    }
}
