namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// Where the work on an appeal stands.
/// </summary>
public enum AppealState
{
    /// <summary>Registered, with nobody to carry it out yet.</summary>
    Registered,

    /// <summary>Somebody carries it out.</summary>
    InWork,

    /// <summary>Its deadline was extended and the applicant was told.</summary>
    Extended,

    /// <summary>Sent on to the body it belongs to: nothing more is done here.</summary>
    Redirected,

    /// <summary>The answer is signed; the appeal waits to be closed.</summary>
    Answered,

    /// <summary>Not considered: an anonymous one, a repeated one or a late complaint.</summary>
    NotConsidered,

    /// <summary>Closed with an outcome.</summary>
    Closed,

    /// <summary>Returned to the applicant to be corrected; the corrected one is registered as a new appeal.</summary>
    Returned,
}
