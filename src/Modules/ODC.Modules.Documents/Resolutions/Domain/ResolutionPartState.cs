namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// Where the part of one person in a resolution stands. A part nobody reported when the resolution is closed stays as it
/// is: the closed resolution asks nothing of anybody.
/// </summary>
public enum ResolutionPartState
{
    /// <summary>It waits for the person.</summary>
    Pending = 0,

    /// <summary>It is reported and waits for the author of the resolution.</summary>
    Reported = 1,

    /// <summary>The report was accepted.</summary>
    Accepted = 2,

    /// <summary>The report was returned: it waits for the person again.</summary>
    Returned = 3,
}
