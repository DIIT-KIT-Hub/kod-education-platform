namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// The state of a contract as people see it (<see cref="ContractStates"/> works it out).
/// </summary>
public enum ContractState
{
    /// <summary>Its document has not been signed or approved.</summary>
    Draft = 0,

    /// <summary>It is in force.</summary>
    Active = 1,

    /// <summary>It is in force, and its end, or the last day to refuse its prolongation, comes soon.</summary>
    Expiring = 2,

    /// <summary>Its term is over and nobody closed it.</summary>
    Expired = 3,

    /// <summary>It was ended early.</summary>
    Terminated = 4,

    /// <summary>It was carried out.</summary>
    Completed = 5,

    /// <summary>The parties annulled its document, and nobody had closed it before.</summary>
    Annulled = 6,
}
