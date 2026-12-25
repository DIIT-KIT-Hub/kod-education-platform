namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// What a citizen turned to the organization with. Each kind is registered in a journal of its own.
/// </summary>
public enum AppealKind
{
    /// <summary>A proposal or a remark: advice on the work of the organization.</summary>
    Proposal,

    /// <summary>A statement: a request to help exercise a right, or a petition.</summary>
    Statement,

    /// <summary>A complaint: a demand to restore a right that was broken.</summary>
    Complaint,

    /// <summary>A request for public information: its deadlines are counted in working days.</summary>
    InformationRequest,
}
