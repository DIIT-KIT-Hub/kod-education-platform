using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Persistence.Seeding;

/// <summary>
/// The members the seeding of the platform and of the modules needs in an organization's database.
/// </summary>
public static class SeedMembers
{
    /// <summary>
    /// Loads the tracked member of an account with its positions, copying the account when the organization does not
    /// know the person yet (the copy is saved with the caller's next save).
    /// </summary>
    /// <param name="target">The organization's database.</param>
    /// <param name="user">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The member.</returns>
    public static async Task<Member> GetTrackedAsync(OrganizationDbContext target, User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(user);
        var member = await target.Members.Include(static m => m.Positions).FirstOrDefaultAsync(m => m.Id == user.Id, cancellationToken);
        if (member is null)
        {
            member = new Member(MemberProfile.Of(user));
            target.Members.Add(member);
        }

        return member;
    }
}
