using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.External.Services;

namespace ODC.Modules.Documents.Documents.External.Commands.IdentifyExternalSigner;

/// <summary>
/// The body of <c>POST /api/v1/external-signing/identification</c>.
/// </summary>
/// <param name="Challenge">The token of the statement.</param>
/// <param name="Signature">The signature with the statement inside (CAdES in base64).</param>
public sealed record IdentifyExternalSignerRequestDto(
    [Display(Name = "Заява")][Required][MaxLength(ExternalChallenges.MaxTokenLength)] string Challenge,
    [Display(Name = "Підпис")][Required][MaxLength(IdentifyExternalSignerRequestDto.MaxSignatureLength)] string Signature)
{
    /// <summary>
    /// The longest signature, in base64: a statement with its certificates and time-stamps takes far less.
    /// </summary>
    public const int MaxSignatureLength = 2 * 1024 * 1024;

    /// <summary>
    /// The longest request.
    /// </summary>
    public const long MaxRequestLength = MaxSignatureLength + (256 * 1024);
}
