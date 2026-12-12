using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Shared.Identity;

/// <summary>
/// The account activation's requests of an account (a port the Identity module answers): what a change of the account
/// must end of them.
/// </summary>
public interface IActivationRequests
{
    /// <summary>
    /// Closes every activation request of the account's former address and of the account itself when its e-mail
    /// changes (review R1-W01): a code e-mailed to the former address opens nothing afterwards, and a password step one
    /// opened is over. The requests are only marked (the address keeps its limits, as an activation leaves them); the
    /// caller's next save of the master database writes them with the change of the address. Nothing happens when the
    /// address stays the same (whatever its case).
    /// </summary>
    /// <param name="user">The account, already holding its new address.</param>
    /// <param name="previousEmail">The former address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the requests are marked.</returns>
    Task CloseForChangedEmailAsync(User user, string? previousEmail, CancellationToken cancellationToken);
}
