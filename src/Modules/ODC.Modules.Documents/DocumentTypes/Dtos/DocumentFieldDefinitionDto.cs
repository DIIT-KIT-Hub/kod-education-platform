using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.DocumentTypes.Dtos;

/// <summary>
/// A field of a document type.
/// </summary>
/// <param name="Key">The stable key.</param>
/// <param name="Label">The name people see.</param>
/// <param name="Kind">What the field holds.</param>
/// <param name="IsRequired">Whether it must be filled in (a flag: set).</param>
/// <param name="MaxLength">The most characters of a text, or <see langword="null"/>.</param>
/// <param name="Options">The options of a choice.</param>
public sealed record DocumentFieldDefinitionDto(
    string Key,
    string Label,
    DocumentFieldKind Kind,
    bool IsRequired,
    int? MaxLength,
    IReadOnlyList<string> Options)
{
    /// <summary>
    /// The fields of a type.
    /// </summary>
    /// <param name="definitions">The definitions.</param>
    /// <returns>The fields in their order.</returns>
    public static IReadOnlyList<DocumentFieldDefinitionDto> Of(IEnumerable<DocumentFieldDefinition> definitions)
        => [.. definitions.Select(static d => new DocumentFieldDefinitionDto(d.Key, d.Label, d.Kind, d.IsRequired, d.MaxLength, d.Options))];
}
