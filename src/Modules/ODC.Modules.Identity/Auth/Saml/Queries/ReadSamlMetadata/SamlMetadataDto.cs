using ODC.Modules.Identity.Auth.Saml.Dtos;

namespace ODC.Modules.Identity.Auth.Saml.Queries.ReadSamlMetadata;

/// <summary>
/// What the metadata of a provider say, for the form of its settings; nothing is saved.
/// </summary>
/// <param name="EntityId">The provider's entity ID.</param>
/// <param name="SsoUrl">The address the browser takes the request to.</param>
/// <param name="Certificates">The certificates the provider signs with.</param>
/// <param name="WantsSignedRequests">Whether the provider asks for signed requests, which the cabinet does not send.</param>
public sealed record SamlMetadataDto(string EntityId, string SsoUrl, IReadOnlyList<SamlCertificateDto> Certificates, bool WantsSignedRequests);
