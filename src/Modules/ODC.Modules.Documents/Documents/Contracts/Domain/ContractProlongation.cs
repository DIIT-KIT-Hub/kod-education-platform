namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// What becomes of a contract when its term ends.
/// </summary>
public enum ContractProlongation
{
    /// <summary>It ends.</summary>
    None = 0,

    /// <summary>It goes on for another period unless a party objects in time.</summary>
    Automatic = 1,
}
