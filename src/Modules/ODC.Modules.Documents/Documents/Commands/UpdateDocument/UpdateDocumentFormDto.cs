using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Packages.Dtos;
using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Documents.Commands.UpdateDocument;

/// <summary>
/// Multipart form that changes a draft or rejected document. Without <see cref="File"/> the current file is kept.
/// </summary>
public sealed class UpdateDocumentFormDto
{
    /// <summary>
    /// Gets or sets the revision of the document the change was made from.
    /// </summary>
    [Display(Name = "Версія документа")]
    [Required]
    public int? Revision { get; set; }

    /// <summary>
    /// Gets or sets the annexes the author was shown, in their order, with their revisions: needed only when the document is sent
    /// by this change, since they go with it.
    /// </summary>
    [Display(Name = "Версії додатків")]
    [MaxLength(Document.MaxAnnexes)]
    public List<AnnexRevisionInputDto> AnnexRevisions { get; set; } = [];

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

    /// <summary>
    /// Gets or sets the tags.
    /// </summary>
    [Display(Name = "Теги")]
    [MaxLength(DocumentTag.MaxPerDocument)]
    public List<string> Tags { get; set; } = [];

    /// <summary>
    /// Gets or sets the counterparties the document names.
    /// </summary>
    [Display(Name = "Контрагенти")]
    [MaxLength(DocumentCounterparty.MaxPerDocument)]
    public List<Guid> CounterpartyIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the unit the document belongs to.
    /// </summary>
    [Display(Name = "Підрозділ")]
    [Required]
    public Guid OrganizationUnitId { get; set; }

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
    /// Gets or sets a value indicating whether the document goes to recipients in the EU (none: kept): PAdES or ASiC-E at B-LT or
    /// B-LTA, signed with ECDSA or RSA keys only.
    /// </summary>
    public bool? SignatureInternational { get; set; }

    /// <summary>
    /// Gets or sets the stages of the route in order.
    /// </summary>
    [Display(Name = "Етапи маршруту")]
    [MaxLength(Document.MaxSigners)]
    public List<RouteStageInputDto> Stages { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether to send the document for signing after saving.
    /// </summary>
    public bool Submit { get; set; }

    /// <summary>
    /// Gets or sets the template the cabinet makes the file from, instead of an uploaded file.
    /// </summary>
    public Guid? TemplateId { get; set; }

    /// <summary>
    /// Gets or sets the text (HTML of the cabinet's editor) the cabinet makes the file of, instead of an uploaded file.
    /// </summary>
    [Display(Name = "Текст документа")]
    [MaxLength(Document.BodyHtmlMaxLength)]
    public string? BodyHtml { get; set; }
}
