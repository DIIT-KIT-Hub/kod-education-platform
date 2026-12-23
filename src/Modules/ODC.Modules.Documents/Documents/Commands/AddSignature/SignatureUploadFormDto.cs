using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Commands.AddSignature;

/// <summary>
/// Multipart form of <c>POST /api/v1/documents/{id}/signatures</c>: a signature created in the browser by the IIT library.
/// </summary>
public sealed class SignatureUploadFormDto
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

    /// <summary>
    /// Gets or sets the key storage type.
    /// </summary>
    [Display(Name = "Вид ключа")]
    [Required]
    public KeyMediaType? KeyMedia { get; set; }

    /// <summary>
    /// Gets or sets the signature whose file the new one was added to (from the signing session).
    /// </summary>
    public Guid? BaseSignatureId { get; set; }
}
