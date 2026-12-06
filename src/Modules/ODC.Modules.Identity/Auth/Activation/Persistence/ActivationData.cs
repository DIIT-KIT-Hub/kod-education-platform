using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Activation.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Identity.Auth.Activation.Persistence;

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
