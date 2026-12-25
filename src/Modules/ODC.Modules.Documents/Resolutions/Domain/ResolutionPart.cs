namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// What a resolution asks of a person.
/// </summary>
public enum ResolutionPart
{
    /// <summary>Answers for the whole of it: their accepted report completes it. Exactly one person.</summary>
    Responsible = 0,

    /// <summary>Helps to carry it out and reports about their own part.</summary>
    CoExecutor = 1,

    /// <summary>Only reads it: nothing is asked of them.</summary>
    ForInformation = 2,
}
