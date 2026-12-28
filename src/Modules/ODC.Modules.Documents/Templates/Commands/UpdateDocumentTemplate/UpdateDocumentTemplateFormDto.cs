using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Templates.Domain;

namespace ODC.Modules.Documents.Templates.Commands.UpdateDocumentTemplate;

/// <summary>
/// Multipart form of <c>PUT /api/v1/document-templates/{id}</c>, beside a new file.
/// </summary>
public sealed class UpdateDocumentTemplateFormDto
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    [Display(Name = "Назва шаблону")]
    [Required]
    [MaxLength(DocumentTemplate.NameMaxLength)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether authors may choose the template.
    /// </summary>
    [Display(Name = "Статус")]
    [Required]
    public bool? IsActive { get; set; }
}
