using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Resolutions.Services;

namespace ODC.Modules.Documents.Resolutions.Commands.SignResolution;

/// <summary>
/// Body of <c>POST /api/v1/resolutions/{id}/signature</c>.
/// </summary>
/// <param name="Token">The token of the statement.</param>
/// <param name="Signature">The base64 of an enveloped CAdES signature whose content is exactly the statement's bytes.</param>
public sealed record SignResolutionRequestDto(
    [Display(Name = "Заява до доручення")][Required][MaxLength(ResolutionStatements.MaxTokenLength)] string Token,
    [Display(Name = "Підпис")][Required][MaxLength(SignResolutionRequestDto.MaxSignatureLength)] string Signature)
{
    /// <summary>
    /// The longest signature accepted, in base64 characters (2 MiB: a short text with the certificates and the validation
    /// data of the long-term levels).
    /// </summary>
    public const int MaxSignatureLength = 2 * 1024 * 1024;

    /// <summary>
    /// The largest request: the signature with the token and the JSON around them.
    /// </summary>
    public const long MaxRequestLength = MaxSignatureLength + (256 * 1024);
}
