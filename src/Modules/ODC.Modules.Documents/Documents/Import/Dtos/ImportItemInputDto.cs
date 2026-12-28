using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Documents.Import.Dtos;

/// <summary>
/// One document of an import as the form sends it: <c>Items[0].File</c>, <c>Items[0].Title</c>.
/// </summary>
public sealed class ImportItemInputDto
{
    /// <summary>
    /// Gets or sets the place of the signed file among the files sent, from 0.
    /// </summary>
    [Display(Name = "Підписаний файл")]
    [Range(0, 1000)]
    public int File { get; set; }

    /// <summary>
    /// Gets or sets the place of the original a separate signature signs.
    /// </summary>
    [Display(Name = "Оригінал")]
    [Range(0, 1000)]
    public int? Original { get; set; }

    /// <summary>
    /// Gets or sets the title; the name of the file when none is given.
    /// </summary>
    [Display(Name = "Назва")]
    [MaxLength(Document.TitleMaxLength)]
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets the type; the one of the whole import when none is given.
    /// </summary>
    [Display(Name = "Вид документа")]
    public Guid? TypeId { get; set; }

    /// <summary>
    /// Gets or sets the day the document itself bears.
    /// </summary>
    [Display(Name = "Дата документа")]
    public DateOnly? DocumentDate { get; set; }

    /// <summary>
    /// Gets or sets the values of the type's own fields (a field left out has no value).
    /// </summary>
    [Display(Name = "Власні поля")]
    [MaxLength(DocumentFields.MaxFields)]
    [AllowNull]
    public List<DocumentFieldInputDto> Fields { get; set => field = value ?? []; } = [];

    /// <summary>
    /// Gets or sets the tags.
    /// </summary>
    [Display(Name = "Теги")]
    [MaxLength(DocumentTag.MaxPerDocument)]
    [AllowNull]
    public List<string> Tags { get; set => field = value ?? []; } = [];

    /// <summary>
    /// Gets or sets the counterparties.
    /// </summary>
    [Display(Name = "Контрагенти")]
    [MaxLength(DocumentCounterparty.MaxPerDocument)]
    [AllowNull]
    public List<Guid> CounterpartyIds { get; set => field = value ?? []; } = [];
}
