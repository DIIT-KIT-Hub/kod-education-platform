namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What a module keeps in the master database that lets somebody in without a sign-in (Integrations: the API keys). A master
/// restored from a copy holds it as it was then, so what was revoked since would work again: the end of the restore
/// (<see cref="PlatformRestoreCompletion"/>) ends it all, like the sign-ins.
/// </summary>
public interface ICredentialCopies
{
    /// <summary>
    /// Ends everything of this kind the restored master holds. May run again.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were ended.</returns>
    Task<int> EndAsync(CancellationToken cancellationToken);
}
