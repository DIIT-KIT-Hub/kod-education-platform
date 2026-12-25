namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// What happened to a resolution.
/// </summary>
public enum ResolutionStep
{
    /// <summary>It was written: the people are asked to carry it out or to read it.</summary>
    Assigned,

    /// <summary>A person reported about their part.</summary>
    Reported,

    /// <summary>The report of a co-executor was accepted.</summary>
    Accepted,

    /// <summary>A report was returned.</summary>
    Returned,

    /// <summary>The report of the responsible person was accepted: the resolution is done.</summary>
    Done,

    /// <summary>It was called off.</summary>
    Cancelled,

    /// <summary>Its last day was moved.</summary>
    DueMoved,

    /// <summary>Its people were changed; the event names the new ones.</summary>
    PeopleChanged,
}
