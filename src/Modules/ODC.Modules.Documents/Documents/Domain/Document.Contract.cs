namespace ODC.Modules.Documents.Documents.Domain;

/// <content>
/// What the terms of a contract need to know of its document.
/// </content>
public sealed partial class Document
{
    /// <summary>
    /// Gets a value indicating whether the route of the document came to its end, signed or approved, the archived one too.
    /// </summary>
    public bool IsCompleted => Status is DocumentStatus.Signed or DocumentStatus.Approved || ArchivedFrom is DocumentStatus.Signed or DocumentStatus.Approved;

    /// <summary>
    /// Begins a change of the contract's terms by the author: only while the document may be edited, and whoever sees it as
    /// it was sent goes on seeing that.
    /// </summary>
    internal void CorrectTerms()
    {
        EnsureEditable();
        KeepSentVersion();
    }
}
