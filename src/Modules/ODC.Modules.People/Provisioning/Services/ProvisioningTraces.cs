using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Provisioning.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.People.Provisioning.Services;

/// <summary>
/// What goes with an erased account: who the person was in their organization's own system.
/// </summary>
/// <param name="master">The master database.</param>
internal sealed class ProvisioningTraces(MasterDbContext master) : IAccountTraces
{
    /// <inheritdoc />
    public async Task ForgetAsync(Guid userId, CancellationToken cancellationToken)
        => master.ProvisionedAccounts.RemoveRange(await master.ProvisionedAccounts.Where(a => a.UserId == userId).ToListAsync(cancellationToken));
}
