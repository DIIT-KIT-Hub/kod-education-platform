using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Documents.Packages.Commands.UpdateAnnex;

/// <summary>
/// Multipart form of <c>PUT /api/v1/documents/{id}/annexes/{annexId}</c>. Without a file the current one is kept.
/// </summary>
public sealed class UpdateAnnexFormDto
{
    /// <summary>
    /// Gets or sets the revision of the annex the change was made from.
    /// </summary>
    [Display(Name = "Версія документа")]
    [Required]
    public int? Revision { get; set; }

    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    [Display(Name = "Назва")]
    [Required]
    [MaxLength(Document.TitleMaxLength)]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    [Display(Name = "Опис")]
    [MaxLength(Document.DescriptionMaxLength)]
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the type.
    /// </summary>
    [Display(Name = "Вид документа")]
    [Required]
    public Guid TypeId { get; set; }

    /// <summary>
    /// Gets or sets the values of the type's own fields (a field left out has no value).
    /// </summary>
    [Display(Name = "Власні поля")]
    [MaxLength(DocumentFields.MaxFields)]
    public List<DocumentFieldInputDto> Fields { get; set; } = [];
}
