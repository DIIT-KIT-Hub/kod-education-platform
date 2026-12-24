using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.DocumentTypes.Dtos;

/// <summary>
/// A value of an own field of a document.
/// </summary>
/// <param name="Key">The key of the field.</param>
/// <param name="Label">The name the field had when the document was saved.</param>
/// <param name="Kind">What the field holds.</param>
/// <param name="Value">The value: a text, a number with a point, a day as <c>yyyy-MM-dd</c>, <c>true</c> or <c>false</c>.</param>
public sealed record DocumentFieldValueDto(string Key, string Label, DocumentFieldKind Kind, string Value)
{
    /// <summary>
    /// The values of a document.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <returns>The values in their order.</returns>
    public static IReadOnlyList<DocumentFieldValueDto> Of(IEnumerable<DocumentFieldValue> values)
        => [.. values.Select(static v => new DocumentFieldValueDto(v.Key, v.Label, v.Kind, v.Value))];
}
