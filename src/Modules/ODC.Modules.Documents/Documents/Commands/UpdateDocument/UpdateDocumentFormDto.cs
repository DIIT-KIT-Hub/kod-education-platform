using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Commands.UpdateDocument;

/// <summary>
/// Multipart form that changes a draft or rejected document. Without <see cref="File"/> the current file is kept.
/// </summary>
public sealed class UpdateDocumentFormDto
{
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
    /// Gets or sets the kind.
    /// </summary>
    [Display(Name = "Вид документа")]
    [Required]
    public DocumentKind? Kind { get; set; }

    /// <summary>
    /// Gets or sets the unit the document belongs to.
    /// </summary>
    [Display(Name = "Підрозділ")]
    [Required]
    public Guid OrganizationUnitId { get; set; }

    /// <summary>
    /// Gets or sets the signing order.
    /// </summary>
    [Display(Name = "Порядок підписання")]
    [Required]
    public SigningMode? SigningMode { get; set; }

    /// <summary>
    /// Gets or sets the signature format every signer signs with (none: kept).
    /// </summary>
    public SignatureFormat? SignatureFormat { get; set; }

    /// <summary>
    /// Gets or sets the packaging of the signatures, CAdES only (none: kept).
    /// </summary>
    public SignaturePackaging? SignaturePackaging { get; set; }

    /// <summary>
    /// Gets or sets the signature level (none: kept).
    /// </summary>
    [Display(Name = "Рівень підпису")]
    [MaxLength(SignatureChain.LevelMaxLength)]
    public string? SignatureLevel { get; set; }

    /// <summary>
    /// Gets or sets the signers in signing order.
    /// </summary>
    public List<Guid> SignerIds { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether to send the document for signing after saving.
    /// </summary>
    public bool Submit { get; set; }
}
