namespace ODC.Platform.Shared.Signatures;

/// <summary>
/// The operator's approval of a downloaded trust list that brings CA certificates nobody trusted before (review R3-N01):
/// such a list is held, the previous one stays in use, and only the operator makes it current (the operator command
/// <c>trust-list</c>, the readiness check). The Documents module answers it.
/// </summary>
public interface ITrustListApproval
{
    /// <summary>
    /// The held trust list, if one waits for the approval.
    /// </summary>
    /// <returns>The held list, or <see langword="null"/>.</returns>
    PendingTrustList? GetPending();

    /// <summary>
    /// Makes the held trust list current and trusts its new CA certificates from now on.
    /// </summary>
    /// <param name="tag">The held list's <see cref="PendingTrustList.Tag"/> as the operator reviewed it (a list held
    /// since then is not approved).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approved list, or <see langword="null"/> when no list with that tag waits.</returns>
    Task<PendingTrustList?> ApproveAsync(string tag, CancellationToken cancellationToken);
}
