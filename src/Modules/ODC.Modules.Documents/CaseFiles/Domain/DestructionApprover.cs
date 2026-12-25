namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// In what capacity a person approves an act of destruction.
/// </summary>
public enum DestructionApprover
{
    /// <summary>For the expert commission: another person who keeps the cases.</summary>
    Expert,

    /// <summary>As the head of the organization.</summary>
    Head,
}
