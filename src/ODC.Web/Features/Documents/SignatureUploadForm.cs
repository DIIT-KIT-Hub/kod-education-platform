using System.ComponentModel.DataAnnotations;
using ODC.Web.Features.Documents.Domain;

namespace ODC.Web.Features.Documents;

/// <summary>
/// Multipart form of <c>POST /api/v1/documents/{id}/signatures</c>: a signature created in the browser by the IIT library.
/// </summary>
public sealed class SignatureUploadForm
{
    /// <summary>
    /// Gets or sets the signature format.
    /// </summary>
    public SignatureFormat Format { get; set; }

    /// <summary>
    /// Gets or sets the packaging.
    /// </summary>
    public SignaturePackaging Packaging { get; set; }

    /// <summary>
    /// Gets or sets the signature level (e.g. <c>B-LT</c>).
    /// </summary>
    [MaxLength(32)]
    public string? Level { get; set; }

    /// <summary>
    /// Gets or sets the key storage type.
    /// </summary>
    public KeyMediaType KeyMedia { get; set; }

    /// <summary>
    /// Gets or sets the signature whose file the new one was added to (from the signing session).
    /// </summary>
    public Guid? BaseSignatureId { get; set; }
}
