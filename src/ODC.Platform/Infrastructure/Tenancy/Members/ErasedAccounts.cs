using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// The erased accounts (<see cref="AccountAnonymization"/>) and their copies in an organization's database: one restored
/// from a backup of before the erasure holds the person's data again (review R5-C03), and the account, which stays erased in
/// the master, says whose it is.
/// </summary>
internal static class ErasedAccounts
{
    /// <summary>
    /// The empty profiles of the erased accounts.
    /// </summary>
    /// <param name="master">The master database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profiles.</returns>
    public static async Task<List<MemberProfile>> ReadAsync(MasterDbContext master, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        var users = await master.Users.AsNoTracking().Where(static u => u.Email!.EndsWith(User.AnonymizedDomain)).ToListAsync(cancellationToken);
        return [.. users.Where(static u => u.IsAnonymized).Select(MemberProfile.Of)];
    }

    /// <summary>
    /// Erases in an organization's database whoever is erased in the master: the profile, the positions (nobody with one is
    /// erased, so those of a backup are of before), the individual permissions and what the modules keep about the person.
    /// </summary>
    /// <param name="organization">The organization's database.</param>
    /// <param name="erased">The empty profiles (<see cref="ReadAsync"/>).</param>
    /// <param name="traces">What the modules keep about people there.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many copies held data.</returns>
    public static async Task<int> ApplyAsync(OrganizationDbContext organization, IReadOnlyCollection<MemberProfile> erased, IEnumerable<IMemberTraces> traces, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(erased);
        ArgumentNullException.ThrowIfNull(traces);
        if (erased.Count == 0)
        {
            return 0;
        }

        var profiles = erased.ToDictionary(static p => p.Id);
        var ids = profiles.Keys.ToList();
        var count = 0;
        foreach (var member in await organization.Members.Where(m => ids.Contains(m.Id)).ToListAsync(cancellationToken))
        {
            var profile = profiles[member.Id];
            if (!string.Equals(member.Email, profile.Email, StringComparison.OrdinalIgnoreCase))
            {
                count++;
            }

            member.Copy(profile);
        }

        organization.StaffPositions.RemoveRange(await organization.StaffPositions.Where(p => ids.Contains(p.UserId)).ToListAsync(cancellationToken));
        organization.UserPermissionOverrides.RemoveRange(await organization.UserPermissionOverrides.Where(o => ids.Contains(o.UserId)).ToListAsync(cancellationToken));
        foreach (var module in traces)
        {
            await module.ForgetAsync(organization, ids, cancellationToken);
        }

        await organization.SaveChangesAsync(cancellationToken);
        return count;
    }
}
