using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Shared.Identity;

/// <summary>
/// The account activation's requests of an account (a port the Identity module answers): what a change of the account
/// must end of them.
/// </summary>
public interface IActivationRequests
{
    /// <summary>
    /// Takes the lock of an address for the rest of the transaction of the master database: no code of it is issued or
    /// checked meanwhile, so an account read after it is not changed by a check before the transaction saves it (review
    /// R1-X02: a change of the address made again after such a race would otherwise lose the next race as well).
    /// </summary>
    /// <param name="email">The address of the account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task LockAddressAsync(string? email, CancellationToken cancellationToken);

    /// <summary>
    /// Closes every activation request of the account's former address and of the account itself when its e-mail
    /// changes (review R1-W01): a code e-mailed to the former address opens nothing afterwards, and a password step one
    /// opened is over. The requests are only marked (the address keeps its limits, as an activation leaves them), by
    /// one statement at once: call it inside the transaction that saves the change of the address
    /// (<see cref="IIdentityService.UpdateAsync(User, Func{Task{SharedKernel.Results.Result}})"/> runs its change in one), so both are written
    /// or neither (review R1-X02). Nothing happens when the address stays the same (whatever its case).
    /// </summary>
    /// <param name="user">The account, already holding its new address.</param>
    /// <param name="previousEmail">The former address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the requests are closed (for good once the transaction commits).</returns>
    Task CloseForChangedEmailAsync(User user, string? previousEmail, CancellationToken cancellationToken);
}
