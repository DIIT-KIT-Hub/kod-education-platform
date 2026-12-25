namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// Whether the parties of a contract disagree on some of its clauses, as far as its protocols tell.
/// </summary>
public enum ContractDisagreementState
{
    /// <summary>No protocol says so.</summary>
    None = 0,

    /// <summary>A protocol of disagreements is linked and not settled yet.</summary>
    Raised = 1,

    /// <summary>Every protocol of disagreements is completed, or a completed protocol settles it.</summary>
    Settled = 2,
}
