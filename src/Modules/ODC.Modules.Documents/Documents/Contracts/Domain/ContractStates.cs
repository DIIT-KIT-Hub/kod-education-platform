using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// The one place that works out the state of a contract: a closing is stored, everything else follows from the document, the
/// term and the day. <see cref="Of"/> and <see cref="In"/> say the same, one of a card and one to the database.
/// </summary>
public static class ContractStates
{
    /// <summary>
    /// The state of a contract.
    /// </summary>
    /// <param name="terms">The card.</param>
    /// <param name="isCompleted">Whether its document is signed or approved (<see cref="Document.IsCompleted"/>).</param>
    /// <param name="today">The current Kyiv day.</param>
    /// <param name="soonDays">How many days ahead the end counts as close.</param>
    /// <returns>The state.</returns>
    public static ContractState Of(ContractTerms terms, bool isCompleted, DateOnly today, int soonDays)
    {
        ArgumentNullException.ThrowIfNull(terms);
        if (terms.Closure is { } closure)
        {
            return closure == ContractClosure.Terminated ? ContractState.Terminated : ContractState.Completed;
        }

        if (!isCompleted)
        {
            return ContractState.Draft;
        }

        // A prolonged contract does not expire: what comes for it is the last day to refuse the prolongation.
        var isAutomatic = terms.Prolongation == ContractProlongation.Automatic;
        if ((isAutomatic ? terms.NoticeOn : terms.EndsOn) is not { } day)
        {
            return ContractState.Active;
        }

        if (day < today)
        {
            return isAutomatic ? ContractState.Active : ContractState.Expired;
        }

        return day <= today.AddDays(soonDays) ? ContractState.Expiring : ContractState.Active;
    }

    /// <summary>
    /// The contracts of a state.
    /// </summary>
    /// <param name="contracts">The cards.</param>
    /// <param name="state">The state.</param>
    /// <param name="today">The current Kyiv day.</param>
    /// <param name="soonDays">How many days ahead the end counts as close.</param>
    /// <returns>The restricted query.</returns>
    public static IQueryable<ContractTerms> In(IQueryable<ContractTerms> contracts, ContractState state, DateOnly today, int soonDays)
    {
        ArgumentNullException.ThrowIfNull(contracts);
        var horizon = today.AddDays(soonDays);
        return state switch
        {
            ContractState.Terminated => contracts.Where(static t => t.Closure == ContractClosure.Terminated),
            ContractState.Completed => contracts.Where(static t => t.Closure == ContractClosure.Completed),
            ContractState.Draft => contracts.Where(static t => t.Closure == null
                && t.Document!.Status != DocumentStatus.Signed
                && t.Document.Status != DocumentStatus.Approved
                && (t.Document.ArchivedFrom == null || (t.Document.ArchivedFrom != DocumentStatus.Signed && t.Document.ArchivedFrom != DocumentStatus.Approved))),
            ContractState.Expired => InForce(contracts).Where(t => t.Prolongation == ContractProlongation.None && t.EndsOn < today),
            ContractState.Expiring => InForce(contracts).Where(t => (t.Prolongation == ContractProlongation.None && t.EndsOn >= today && t.EndsOn <= horizon)
                || (t.Prolongation == ContractProlongation.Automatic && t.NoticeOn >= today && t.NoticeOn <= horizon)),
            _ => InForce(contracts).Where(t => (t.Prolongation == ContractProlongation.None && (t.EndsOn == null || t.EndsOn > horizon))
                || (t.Prolongation == ContractProlongation.Automatic && (t.NoticeOn == null || t.NoticeOn < today || t.NoticeOn > horizon))),
        };
    }

    /// <summary>
    /// The contracts whose document is signed or approved, the archived ones too, and which nobody closed.
    /// </summary>
    /// <param name="contracts">The cards.</param>
    /// <returns>The restricted query.</returns>
    public static IQueryable<ContractTerms> InForce(IQueryable<ContractTerms> contracts)
    {
        ArgumentNullException.ThrowIfNull(contracts);
        return contracts.Where(static t => t.Closure == null
            && (t.Document!.Status == DocumentStatus.Signed
                || t.Document.Status == DocumentStatus.Approved
                || t.Document.ArchivedFrom == DocumentStatus.Signed
                || t.Document.ArchivedFrom == DocumentStatus.Approved));
    }
}
