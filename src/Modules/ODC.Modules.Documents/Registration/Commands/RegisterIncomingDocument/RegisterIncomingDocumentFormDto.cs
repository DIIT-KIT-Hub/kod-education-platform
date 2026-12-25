using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Registration.Domain;

namespace ODC.Modules.Documents.Registration.Commands.RegisterIncomingDocument;

/// <summary>
/// Multipart form of <c>POST /api/v1/incoming-documents</c>, beside the file.
/// </summary>
public sealed class RegisterIncomingDocumentFormDto
{
    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    [Display(Name = "Назва")]
    [Required]
    [MaxLength(Document.TitleMaxLength)]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the type.
    /// </summary>
    [Display(Name = "Вид документа")]
    [Required]
    public Guid TypeId { get; set; }

    /// <summary>
    /// Gets or sets the unit the document is for.
    /// </summary>
    [Display(Name = "Підрозділ")]
    [Required]
    public Guid OrganizationUnitId { get; set; }

    /// <summary>
    /// Gets or sets the journal.
    /// </summary>
    [Display(Name = "Журнал реєстрації")]
    [Required]
    public Guid JournalId { get; set; }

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
    /// Gets or sets the correspondent in the directory of counterparties.
    /// </summary>
    public Guid? CorrespondentId { get; set; }

    /// <summary>
    /// Gets or sets the name of a correspondent outside the directory.
    /// </summary>
    [Display(Name = "Кореспондент")]
    [MaxLength(DocumentRegistration.CorrespondentNameMaxLength)]
    public string? CorrespondentName { get; set; }

    /// <summary>
    /// Gets or sets the number the correspondent gave the document.
    /// </summary>
    [Display(Name = "Номер кореспондента")]
    [MaxLength(DocumentRegistration.CorrespondentNumberMaxLength)]
    public string? CorrespondentNumber { get; set; }

    /// <summary>
    /// Gets or sets the date the correspondent gave it.
    /// </summary>
    public DateOnly? CorrespondentDate { get; set; }

    /// <summary>
    /// Gets or sets how it arrived.
    /// </summary>
    public CorrespondenceWay? Way { get; set; }

    /// <summary>
    /// Gets or sets what it is about.
    /// </summary>
    [Display(Name = "Короткий зміст")]
    [MaxLength(DocumentRegistration.SummaryMaxLength)]
    public string? Summary { get; set; }

    /// <summary>
    /// Gets or sets how many sheets it has.
    /// </summary>
    public int? SheetCount { get; set; }

    /// <summary>
    /// Gets or sets how many annexes came with it.
    /// </summary>
    public int? AnnexCount { get; set; }
}
