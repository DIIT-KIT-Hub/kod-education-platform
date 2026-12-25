namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// Where a resolution stands.
/// </summary>
public enum ResolutionState
{
    /// <summary>It is being carried out.</summary>
    Active = 0,

    /// <summary>Its author accepted the report of the person responsible.</summary>
    Done = 1,

    /// <summary>It was called off.</summary>
    Cancelled = 2,

    /// <summary>It waits for its author's signature: its people neither see it nor are told of it.</summary>
    Draft = 3,
}
