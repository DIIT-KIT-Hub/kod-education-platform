namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// What a section of the report counts the appeals by.
/// </summary>
public enum AppealReportDimension
{
    /// <summary>All of them together.</summary>
    Total,

    /// <summary>By kind.</summary>
    Kind,

    /// <summary>By topic.</summary>
    Topic,

    /// <summary>By the way they came.</summary>
    Way,

    /// <summary>By outcome, those that are considered.</summary>
    Outcome,

    /// <summary>By the unit that answers them.</summary>
    Unit,
}
