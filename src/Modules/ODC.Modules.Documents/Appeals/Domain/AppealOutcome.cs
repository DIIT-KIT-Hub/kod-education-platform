namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// What came of an appeal.
/// </summary>
public enum AppealOutcome
{
    /// <summary>What was asked is done.</summary>
    Satisfied,

    /// <summary>An explanation was given.</summary>
    Explained,

    /// <summary>What was asked is refused.</summary>
    Refused,

    /// <summary>Sent on to another body.</summary>
    Redirected,

    /// <summary>Something else.</summary>
    Other,

    /// <summary>Returned to the applicant to be corrected.</summary>
    Returned,
}
