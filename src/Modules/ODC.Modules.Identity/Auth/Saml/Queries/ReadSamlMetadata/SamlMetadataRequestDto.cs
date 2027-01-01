using System.ComponentModel.DataAnnotations;
using ODC.Modules.Identity.Auth.Sso.Domain;

namespace ODC.Modules.Identity.Auth.Saml.Queries.ReadSamlMetadata;

/// <summary>
/// Body of <c>POST /api/v1/sign-in-providers/saml-metadata</c>: the document itself, or its address.
/// </summary>
/// <param name="Metadata">The document.</param>
/// <param name="Address">Its address (HTTPS, a public name), read once when no document is given.</param>
public sealed record SamlMetadataRequestDto(
    [Display(Name = "Метадані провайдера")][MaxLength(SamlMetadataRequestDto.MetadataMaxLength)] string? Metadata,
    [Display(Name = "Адреса метаданих")][MaxLength(ProviderAddress.MaxLength)] string? Address)
{
    /// <summary>
    /// The longest document.
    /// </summary>
    public const int MetadataMaxLength = 256 * 1024;
}
