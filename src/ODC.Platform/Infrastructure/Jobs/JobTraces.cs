using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// The traces of an erased person among the jobs: their own are ended, and every prepared file and report of the
/// organization expires, since a file somebody else ordered may name them.
/// </summary>
internal sealed class JobTraces : IMemberTraces
{
    /// <inheritdoc />
    public async Task ForgetAsync(OrganizationDbContext organization, IReadOnlyCollection<Guid> members, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(members);
        if (members.Count == 0)
        {
            return;
        }

        await JobHygiene.CloseOfAsync(organization, members, cancellationToken);
        await JobHygiene.ExpireEverythingAsync(organization, cancellationToken);
    }
}
