using ODC.Modules.Documents.Contracts.Dtos;

namespace ODC.Modules.Documents.Contracts.Services;

/// <summary>
/// The operator's approval of a downloaded trust list that brings CA certificates or servers of providers nobody trusted
/// before (reviews R3-N01, R3-T06): such a list is held, the previous one stays in use, and only the operator makes it
/// current (the operator command <c>trust-list</c>, the readiness check). The approval is kept in the master database,
/// so every server of the cabinet takes the list.
/// </summary>
public interface ITrustListApproval
{
    /// <summary>
    /// The trust list this server holds, if it still waits for the approval (one the operator approved meanwhile, on
    /// any server, becomes current here instead).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The held list, or <see langword="null"/>.</returns>
    Task<PendingTrustListDto?> GetPendingAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Makes the held trust list current and trusts its new CA certificates and servers from now on, on every server.
    /// </summary>
    /// <param name="tag">The held list's <see cref="PendingTrustListDto.Tag"/> as the operator reviewed it (a list held
    /// since then is not approved).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approved list, or <see langword="null"/> when no list with that tag waits.</returns>
    Task<PendingTrustListDto?> ApproveAsync(string tag, CancellationToken cancellationToken);
}
