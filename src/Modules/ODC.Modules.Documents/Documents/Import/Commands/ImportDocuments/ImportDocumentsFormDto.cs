using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using ODC.Modules.Documents.Documents.Import.Dtos;

namespace ODC.Modules.Documents.Documents.Import.Commands.ImportDocuments;

/// <summary>
/// The form of an import; its files are the field <c>files</c>.
/// </summary>
public sealed class ImportDocumentsFormDto
{
    /// <summary>
    /// Gets or sets a value indicating whether the documents are created. Without it the files are only checked and nothing
    /// is stored.
    /// </summary>
    public bool Commit { get; set; }

    /// <summary>
    /// Gets or sets the unit the documents are registered in.
    /// </summary>
    [Display(Name = "Підрозділ")]
    [Required]
    public Guid OrganizationUnitId { get; set; }

    /// <summary>
    /// Gets or sets the type of the documents that name none of their own ("Other" when not given).
    /// </summary>
    [Display(Name = "Вид документа")]
    public Guid? TypeId { get; set; }

    /// <summary>
    /// Gets or sets the documents. Without any, every file is one, and separate signatures are paired with their originals
    /// by the names.
    /// </summary>
    [Display(Name = "Документи")]
    [MaxLength(ImportDocumentsCommand.MaxFiles)]
    [AllowNull]
    public List<ImportItemInputDto> Items { get; set => field = value ?? []; } = [];
}
