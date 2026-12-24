namespace ODC.Modules.Documents.DocumentTypes.Domain;

/// <summary>
/// The value of a field of a document, with the label and the kind the field had when the document was saved: a later
/// change of the type leaves the documents readable as they were written.
/// </summary>
/// <param name="Key">The key of the field.</param>
/// <param name="Label">The name of the field at the save.</param>
/// <param name="Kind">What the field held at the save.</param>
/// <param name="Value">
/// The value in one written form: a text as it is, a number with a point, a day as <c>yyyy-MM-dd</c>, a flag as
/// <c>true</c> or <c>false</c>.
/// </param>
public sealed record DocumentFieldValue(string Key, string Label, DocumentFieldKind Kind, string Value)
{
    /// <summary>
    /// The value as the audit trail writes it.
    /// </summary>
    /// <returns>The label with the value.</returns>
    public override string ToString() => $"{Label}: {Value}";
}
