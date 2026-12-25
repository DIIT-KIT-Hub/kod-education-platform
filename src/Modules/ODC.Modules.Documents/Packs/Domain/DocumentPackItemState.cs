namespace ODC.Modules.Documents.Packs.Domain;

/// <summary>
/// What installing a pack does with one of its types or with its route.
/// </summary>
public enum DocumentPackItemState
{
    /// <summary>It will be created.</summary>
    New = 0,

    /// <summary>The pack created it before and the organization deleted it: it is created only when asked for.</summary>
    Removed = 1,

    /// <summary>The organization has it.</summary>
    Exists = 2,

    /// <summary>Another type or route of the organization has its name.</summary>
    NameTaken = 3,

    /// <summary>Another type of the organization gives the same numbers.</summary>
    NumberTaken = 4,

    /// <summary>Nobody, or more than one unit, holds a position the route needs.</summary>
    PositionsMissing = 5,

    /// <summary>The person may not keep the base routes.</summary>
    NotAllowed = 6,

    /// <summary>The organization has as many base routes as it may.</summary>
    LimitReached = 7,
}
