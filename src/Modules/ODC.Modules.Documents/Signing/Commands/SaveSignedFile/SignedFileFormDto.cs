using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Signing.Commands.SaveSignedFile;

/// <summary>
/// Multipart form of <c>POST /api/v1/signing/files</c>: the parameters of a signature the file signing tool made.
/// </summary>
public sealed class SignedFileFormDto
{
    /// <summary>
    /// Gets or sets the signature format.
    /// </summary>
    [Display(Name = "Формат підпису")]
    [Required]
    public SignatureFormat? Format { get; set; }

    /// <summary>
    /// Gets or sets the packaging.
    /// </summary>
    [Display(Name = "Розміщення підпису")]
    [Required]
    public SignaturePackaging? Packaging { get; set; }

    /// <summary>
    /// Gets or sets the signature level (e.g. <c>B-LT</c>).
    /// </summary>
    [Display(Name = "Рівень підпису")]
    [MaxLength(DocumentSignature.LevelMaxLength)]
    public string? Level { get; set; }
}
