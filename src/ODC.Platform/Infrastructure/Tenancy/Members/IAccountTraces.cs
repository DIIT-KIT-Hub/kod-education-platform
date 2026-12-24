using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// What a module keeps in the master database about an account and what must not outlive its erasure (Notifications: how the
/// person wants to be told). The platform knows no module's table, so <see cref="AccountAnonymization"/> asks every module,
/// also when it erases an account again after a restore.
/// </summary>
public interface IAccountTraces
{
    /// <summary>
    /// Marks for removal, in the master's unit of work of the scope, everything the module keeps about an account. The caller
    /// saves it with the erased account.
    /// </summary>
    /// <param name="userId">The account (a <see cref="User"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when everything is marked.</returns>
    Task ForgetAsync(Guid userId, CancellationToken cancellationToken);
}
