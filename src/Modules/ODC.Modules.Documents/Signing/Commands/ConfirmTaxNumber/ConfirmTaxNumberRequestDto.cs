using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;

/// <summary>
/// Body of <c>POST /api/v1/signing/tax-number/confirmation</c>: the challenge and its signature.
/// </summary>
/// <param name="Challenge">The token of <c>POST /api/v1/signing/tax-number/challenge</c>.</param>
/// <param name="Signature">
/// The base64 of an enveloped CAdES signature file (<c>.p7s</c>, any CAdES level) whose content is exactly the bytes of
/// the challenge's <c>data</c>.
/// </param>
public sealed record ConfirmTaxNumberRequestDto(
    [Required][MaxLength(1024)] string Challenge,
    [Required][MaxLength(ConfirmTaxNumberRequestDto.MaxSignatureLength)] string Signature)
{
    /// <summary>
    /// The longest signature accepted, in base64 characters (2 MiB: a confirmation holds a short text, the certificates
    /// and, at the long-term levels, the validation data).
    /// </summary>
    public const int MaxSignatureLength = 2 * 1024 * 1024;
}
