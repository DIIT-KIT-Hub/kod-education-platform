using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Templates.Domain;

namespace ODC.Modules.Documents.Templates.Commands.CreateDocumentTemplate;

/// <summary>
/// Multipart form of <c>POST /api/v1/document-templates</c>, beside the file.
/// </summary>
public sealed class CreateDocumentTemplateFormDto
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    [Display(Name = "Назва шаблону")]
    [Required]
    [MaxLength(DocumentTemplate.NameMaxLength)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the type of documents made from it.
    /// </summary>
    [Display(Name = "Вид документа")]
    [Required]
    public Guid TypeId { get; set; }
}
