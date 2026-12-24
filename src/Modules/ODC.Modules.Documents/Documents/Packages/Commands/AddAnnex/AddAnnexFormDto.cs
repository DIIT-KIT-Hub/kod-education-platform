using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;

/// <summary>
/// Multipart form of <c>POST /api/v1/documents/{id}/annexes</c>, beside the file.
/// </summary>
public sealed class AddAnnexFormDto
{
    /// <summary>
    /// Gets or sets the title (none: «Додаток N до …»).
    /// </summary>
    [Display(Name = "Назва")]
    [MaxLength(Document.TitleMaxLength)]
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    [Display(Name = "Опис")]
    [MaxLength(Document.DescriptionMaxLength)]
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the type (none: the main document's).
    /// </summary>
    [Display(Name = "Вид документа")]
    public Guid? TypeId { get; set; }

    /// <summary>
    /// Gets or sets the values of the type's own fields (none with the main document's type: its values).
    /// </summary>
    [Display(Name = "Власні поля")]
    [MaxLength(DocumentFields.MaxFields)]
    public List<DocumentFieldInputDto> Fields { get; set; } = [];
}
