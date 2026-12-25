namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// How long the documents of a case are kept.
/// </summary>
public enum CaseRetentionKind
{
    /// <summary>A number of years after the year the case was closed in.</summary>
    Years,

    /// <summary>For ever: such a case never gets into an act of destruction.</summary>
    Permanent,

    /// <summary>Until they are no longer needed: the organization decides from the year after the closing on.</summary>
    UntilNoLongerNeeded,
}
