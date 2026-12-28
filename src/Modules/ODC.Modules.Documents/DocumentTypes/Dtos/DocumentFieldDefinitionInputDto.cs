using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.DocumentTypes.Dtos;

/// <summary>
/// A field of a document type as an administrator sends it.
/// </summary>
/// <param name="Key">The stable key: lower-case latin letters, digits and underscores, a letter first.</param>
/// <param name="Label">The name people see.</param>
/// <param name="Kind">What the field holds.</param>
/// <param name="IsRequired">Whether every document of the type must fill it in.</param>
/// <param name="MaxLength">The most characters of a text (none: the most its kind allows).</param>
/// <param name="Options">The options of a choice.</param>
/// <param name="Meaning">What the value says of the document, when the cabinet is to know it (left out: nothing).</param>
public sealed record DocumentFieldDefinitionInputDto(
    [Display(Name = "Ключ поля")][Required][MaxLength(DocumentFields.KeyMaxLength)] string Key,
    [Display(Name = "Назва поля")][Required][MaxLength(DocumentFields.LabelMaxLength)] string Label,
    [Display(Name = "Тип поля")][Required] DocumentFieldKind? Kind,
    [Display(Name = "Обов'язковість поля")][Required] bool? IsRequired,
    int? MaxLength,
    [Display(Name = "Варіанти поля")][MaxLength(DocumentFields.MaxOptions)] IReadOnlyList<string>? Options,
    DocumentFieldMeaning? Meaning = null)
{
    /// <summary>
    /// Reads the fields of a request (their annotations have been checked; a JSON <c>null</c> among them is left out).
    /// </summary>
    /// <param name="fields">The fields as they were sent.</param>
    /// <returns>The definitions.</returns>
    public static IReadOnlyList<DocumentFieldDefinition> Read(IEnumerable<DocumentFieldDefinitionInputDto>? fields)
        => [.. (fields ?? []).OfType<DocumentFieldDefinitionInputDto>().Select(static f => new DocumentFieldDefinition(f.Key, f.Label, f.Kind!.Value, f.IsRequired!.Value, f.MaxLength, f.Options ?? [], f.Meaning))];
}
