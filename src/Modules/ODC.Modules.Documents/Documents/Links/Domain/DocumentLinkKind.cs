namespace ODC.Modules.Documents.Documents.Links.Domain;

/// <summary>
/// How a document is linked to another one; the other one's card says it the other way round.
/// </summary>
public enum DocumentLinkKind
{
    /// <summary>The two belong together.</summary>
    Related = 0,

    /// <summary>The document replaces the other one.</summary>
    Replaces = 1,

    /// <summary>The document is an annex to the other one.</summary>
    AnnexTo = 2,

    /// <summary>The document answers the other one.</summary>
    AnswerTo = 3,
}
