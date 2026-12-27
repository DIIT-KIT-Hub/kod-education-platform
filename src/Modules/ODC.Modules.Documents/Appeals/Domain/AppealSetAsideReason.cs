namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// Why an appeal is not considered: the law on citizens' appeals, articles 8 and 17 (checked 2026-12-26). The legal incapacity of
/// the applicant is no reason: the Constitutional Court found that rule unconstitutional.
/// </summary>
public enum AppealSetAsideReason
{
    /// <summary>It names nobody; decided as it is registered.</summary>
    Anonymous,

    /// <summary>The same person turned with the same matter, and it was answered on its merits.</summary>
    Repeated,

    /// <summary>A complaint filed after the time the law gives for it.</summary>
    LateComplaint,
}
