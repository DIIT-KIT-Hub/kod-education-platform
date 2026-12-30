namespace ODC.Modules.Documents.Templates.Domain;

/// <summary>
/// Where the value of a place of a template comes from.
/// </summary>
public enum TemplateFieldSource
{
    /// <summary>
    /// An own field of the type, which the author fills in.
    /// </summary>
    TypeField,

    /// <summary>
    /// The title of the document.
    /// </summary>
    Title,

    /// <summary>
    /// What the cabinet fills in by itself: the number, the day, the author, the signers.
    /// </summary>
    Automatic,
}
