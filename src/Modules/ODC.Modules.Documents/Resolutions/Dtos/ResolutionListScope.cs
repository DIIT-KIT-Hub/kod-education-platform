namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// Whose resolutions a list shows.
/// </summary>
public enum ResolutionListScope
{
    /// <summary>Those that ask, or asked, something of the user or of a colleague they stand in for.</summary>
    Assigned = 0,

    /// <summary>Those the user wrote.</summary>
    Issued = 1,

    /// <summary>Those under control in the units the user watches.</summary>
    Controlled = 2,
}
