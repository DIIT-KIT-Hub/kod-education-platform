namespace ODC.Modules.Documents.Documents.Capture.Domain;

/// <summary>
/// What the look for a requisite in the text of a file came to. None says that a document is right or wrong.
/// </summary>
public enum RequisiteOutcome
{
    /// <summary>The text has it.</summary>
    Found = 1,

    /// <summary>It was not found in the text; the document may still have it.</summary>
    NotFoundInText = 2,

    /// <summary>The cabinet did not look for it: a person does.</summary>
    NotChecked = 3,
}
