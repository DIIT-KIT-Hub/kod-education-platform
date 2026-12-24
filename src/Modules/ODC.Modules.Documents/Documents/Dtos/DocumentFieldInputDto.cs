using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// A value of an own field as an author sends it: a form names its fields <c>Fields[0].Key</c>, <c>Fields[0].Value</c>.
/// </summary>
public sealed class DocumentFieldInputDto
{
    /// <summary>
    /// Gets or sets the key of the field.
    /// </summary>
    [Display(Name = "Ключ поля")]
    [Required]
    [MaxLength(DocumentFields.KeyMaxLength)]
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the value: a text, a number, a day as <c>yyyy-MM-dd</c>, <c>true</c> or <c>false</c>; none for an empty
    /// field.
    /// </summary>
    [Display(Name = "Значення поля")]
    [MaxLength(DocumentFields.MultilineMaxLength * 2)]
    public string? Value { get; set; }

    /// <summary>
    /// Reads the values of a request (their annotations have been checked).
    /// </summary>
    /// <param name="fields">The values as they were sent.</param>
    /// <returns>The values.</returns>
    public static IReadOnlyList<DocumentFieldInput> Read(IEnumerable<DocumentFieldInputDto>? fields)
        => [.. (fields ?? []).OfType<DocumentFieldInputDto>().Select(static f => new DocumentFieldInput(f.Key, f.Value))];
}
