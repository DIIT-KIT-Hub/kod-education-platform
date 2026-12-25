namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// The state of an act of destruction.
/// </summary>
public enum DestructionActState
{
    /// <summary>It waits for one or both of its approvals.</summary>
    Pending,

    /// <summary>Both approvals are given; it may be carried out for a limited time.</summary>
    Approved,

    /// <summary>An approver refused it.</summary>
    Refused,

    /// <summary>It was called off before it was carried out.</summary>
    Cancelled,

    /// <summary>It is being carried out.</summary>
    Executing,

    /// <summary>It was carried out.</summary>
    Executed,
}
