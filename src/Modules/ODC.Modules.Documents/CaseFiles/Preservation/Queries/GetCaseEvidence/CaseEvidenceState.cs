namespace ODC.Modules.Documents.CaseFiles.Preservation.Queries.GetCaseEvidence;

/// <summary>
/// Where the evidence record of a case stands.
/// </summary>
public enum CaseEvidenceState
{
    /// <summary>The case has no record and gets none: it is open, empty or destroyed, or the stamping is off.</summary>
    None,

    /// <summary>The case waits for its first stamp.</summary>
    Waiting,

    /// <summary>The record is kept and its renewal is not due.</summary>
    Kept,

    /// <summary>The time of the renewal has come and it is not done yet.</summary>
    RenewalDue,
}
