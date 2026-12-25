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

    /// <summary>The document is the act that annulled the other one; the cabinet alone makes such a link.</summary>
    Annuls = 10,
}
