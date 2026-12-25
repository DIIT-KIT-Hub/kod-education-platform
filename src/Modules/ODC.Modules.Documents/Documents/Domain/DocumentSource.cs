namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// What the file of a document is made of when nobody uploads one: a template or a text written in the cabinet.
/// </summary>
/// <param name="TemplateId">The template, or <see langword="null"/>.</param>
/// <param name="BodyHtml">The text (HTML of the cabinet's editor), or <see langword="null"/>.</param>
public sealed record DocumentSource(Guid? TemplateId, string? BodyHtml)
{
    /// <summary>
    /// Gets the source of an uploaded file: none.
    /// </summary>
    public static DocumentSource None { get; } = new(null, null);

    /// <summary>
    /// Gets a value indicating whether there is neither a template nor a text.
    /// </summary>
    public bool IsEmpty => TemplateId is null && BodyHtml is null;
}
